/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "route.hpp"

#include <audioclient.h>
#include <cstring>
#include <memory>

#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <string_view>
#include <thread>

namespace
{
/*******************************************************************************
 ** Keep checks active in Release configurations.
 ******************************************************************************/
void check(bool condition, const char* message)
{
   if(!condition)
   {
      std::fprintf(stderr, "%s\n", message);
      std::exit(EXIT_FAILURE);
   }
}



/*******************************************************************************
 ** Query the externally observable state of the Windows host.
 ******************************************************************************/
unda22_playback_info snapshot(const unda22_player* player)
{
   unda22_playback_info result{};
   check(unda22_player_query(player, &result) == UNDA22_OK, "Snapshot");
   return result;
}



/*******************************************************************************
 ** Wait a bounded time for play, pause or an actionable endpoint error.
 ******************************************************************************/
unda22_playback_info settle(unda22_player* player, bool running, uint64_t previous_position = 0)
{
   for(int i = 0; i < 500; ++i)
   {
      const auto info = snapshot(player);
      if((running && info.active && info.position > previous_position) || (!running && !info.active) || info.device_error)
      {
         return info;
      }
      std::this_thread::sleep_for(std::chrono::milliseconds(10));
   }
   return snapshot(player);
}



/*******************************************************************************
 ** Never play audible audio in an automated test. The optional endpoint run
 ** submits digital silence, while advancing the real synthesis and packet path.
 ******************************************************************************/
void endpoint(unda22_player* player, uint32_t source_rate)
{
   check(unda22_player_volume(player, 0) == UNDA22_OK, "Mute before play");
   const auto direction = snapshot(player).pending;
   check(direction == UNDA22_HOLD || direction == UNDA22_MOVE, "Missing initial direction");
   using Clock = std::chrono::steady_clock;
   const auto requested = Clock::now();
   check(unda22_player_play(player, 1) == UNDA22_OK, "Play");
   const auto start = settle(player, true);
   const auto startup = std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now() - requested).count();
   std::printf("mix %u Hz %u channels %u bits hr 0x%08x\n", start.mix_rate, start.mix_channels, start.mix_bits, static_cast<unsigned>(start.device_error));
   check(start.active && start.position && start.mix_rate && start.mix_channels && start.mix_bits, "No endpoint");
   // The first downbeat can fall between device packets. Wait for the producer to acknowledge it.
   const auto deadline = Clock::now() + std::chrono::seconds(4);
   while(snapshot(player).pending && Clock::now() < deadline)
   {
      std::this_thread::sleep_for(std::chrono::milliseconds(10));
   }
   const auto pause = Clock::now();
   check(unda22_player_play(player, 0) == UNDA22_OK, "Pause");
   const auto paused = settle(player, false);
   const auto drain = std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now() - pause).count();
   std::printf("first submitted packet %lld ms, muted pause to idle %lld ms\n", startup, drain);
   check(!paused.active && paused.state == UNDA22_PAUSED && paused.position > start.position + source_rate * 3 / 2, "Pause did not settle");
   const bool hold = direction == UNDA22_HOLD;
   check(!paused.pending && (hold ? paused.held && !paused.answering : paused.answering && !paused.held), "Direction not submitted before pause");
   if(hold)
   {
      check(unda22_player_direct(player, UNDA22_MODE_LESS_MELODY) == UNDA22_OK, "Queue mode while held");
   }
   std::this_thread::sleep_for(std::chrono::milliseconds(80));
   check(snapshot(player).position == paused.position, "Advanced during pause");
   check(unda22_player_resume(player) == UNDA22_OK, "Resume on same device");
   const auto resumed = settle(player, true, paused.position);
   check(resumed.active && resumed.position > paused.position, "No new packet after media resume");
   check(unda22_player_interrupt(player) == UNDA22_OK, "Suspend");
   const auto lost = settle(player, false);
   check(lost.state == UNDA22_DEVICE_LOST && !lost.active, "Unsafe automatic resume");
   check(unda22_player_resume(player) == UNDA22_OK && snapshot(player).state == UNDA22_DEVICE_LOST, "Media key cleared loss");
   std::this_thread::sleep_for(std::chrono::milliseconds(120));
   check(snapshot(player).position == lost.position, "Leaked to new route");
   check(unda22_player_play(player, 1) == UNDA22_OK, "Deliberate recovery");
   const auto recovered = settle(player, true, lost.position);
   check(recovered.active && recovered.position > lost.position, "No new packet after recovery");
   std::this_thread::sleep_for(std::chrono::seconds(1));
   const auto final = snapshot(player);
   for(const auto& info : {resumed, lost, recovered, final})
   {
      check(info.held == paused.held && info.answering == paused.answering && info.phrase_origin == paused.phrase_origin, "Lost phrase context");
      check(info.mode == paused.mode && info.pending_mode == (hold ? UNDA22_MODE_LESS_MELODY : UNDA22_CONTINUE), "Lost mode context");
   }
   std::printf("%s frames paused %llu resumed %llu interrupted %llu recovered %llu\n", hold ? "hold" : "move",
               paused.position, resumed.position, lost.position, recovered.position);
   std::printf("frames %llu buffered %u underruns %llu late renders %llu\n", final.position, final.buffered_frames, final.underruns, final.late_renders);
   check(final.position > lost.position && final.underruns == 0 && final.buffered_frames > 0, "Transport stalled");
   check((final.musical_event & 255) > 0, "No submitted bass note");
   check(final.active && final.source_rate == source_rate && final.device_error == 0, "Recovery format");
   std::array<float, 8192> meter{};
   check(unda22_player_samples(player, final.position, meter.data(), meter.size()) == UNDA22_OK, "Missing meter samples");
   check(std::ranges::any_of(meter, [](float sample)
                             { return std::abs(sample) > 0.01f; }),
         "Muted playback lost the pre-gain master");
   std::printf("source %u Hz, Windows mix %u Hz, stereo history present\n", final.source_rate, final.mix_rate);
   FILETIME created{}, exited{}, kernel{}, user{};
   check(GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user) != 0, "Process CPU counters");
   const auto ticks = [](FILETIME time)
   { return (static_cast<uint64_t>(time.dwHighDateTime) << 32) | time.dwLowDateTime; };
   const double seconds = std::chrono::duration<double>(Clock::now() - requested).count();
   const double cpu = static_cast<double>(ticks(kernel) + ticks(user)) / (100000.0 * seconds * GetActiveProcessorCount(ALL_PROCESSOR_GROUPS));
   std::printf("elapsed %.2f s, process CPU %.3f%% of machine\n", seconds, cpu);
   char rate[16]{};
   size_t needed = 0;
   check(getenv_s(&needed, rate, sizeof(rate), "UNDA22_TEST_MIX_RATE") == 0, "Invalid expected mix");
   if(needed)
   {
      char actual[16]{};
      std::snprintf(actual, sizeof(actual), "%u", start.mix_rate);
      check(std::string_view(rate) == actual && start.mix_rate == final.mix_rate, "Wrong endpoint for the requested test rate");
   }
}



/*******************************************************************************
 ** No monitoring client is open during an ordinary pause. A queued media
 ** event can resume the same headphones but cannot change the destination.
 ******************************************************************************/
void paused_route()
{
   auto queue = std::make_unique<unda::Playback>();
   constexpr wchar_t approved[] = L"headphones";
   constexpr wchar_t reconnected[] = L"headphones";
   constexpr wchar_t replacement[] = L"speakers";
   std::atomic<HRESULT> error{S_OK};
   check(unda::check_route(*queue, nullptr, approved) == S_FALSE, "Paused activation");
   queue->play();
   check(unda::check_route(*queue, nullptr, approved) == S_OK, "Explicit first play");
   check(!queue->resume(), "Duplicate media request");
   queue->pause();
   check(queue->resume() && queue->state() == UNDA22_PLAYING, "Media play from pause");
   check(unda::check_route(*queue, approved, reconnected) == S_OK, "Same endpoint after pause");
   check(unda::check_route(*queue, nullptr, approved) == AUDCLNT_E_DEVICE_INVALIDATED, "No approved endpoint");
   check(unda::check_route(*queue, approved, nullptr) == AUDCLNT_E_DEVICE_INVALIDATED, "Missing default on resume");
   queue->pause();
   check(queue->state() == UNDA22_PAUSED && queue->resume(), "Repeated media pause");
   const auto status = unda::check_route(*queue, approved, replacement);
   check(status == AUDCLNT_E_DEVICE_INVALIDATED, "Media key approved speaker fallback");
   unda::finish_attempt(*queue, error, status);
   check(!queue->resume() && queue->state() == UNDA22_DEVICE_LOST, "Delayed key cleared loss");
   check(unda::check_route(*queue, approved, approved) == S_FALSE, "Reconnect bypassed deliberate play");
   queue->play();
   check(unda::check_route(*queue, approved, replacement) == S_OK, "Deliberate retry blocked");
   queue->pause();
   check(queue->resume(), "Delayed resume");
   check(unda::check_route(*queue, approved, replacement) == AUDCLNT_E_DEVICE_INVALIDATED, "Stale activation");
   queue->lost();
   check(!queue->resume(), "Lost state changed after a stale media command");
}



/*******************************************************************************
 ** Simulate a private route changing to speakers, a missing default, and
 ** repeated removals. No OS default or physical device is changed.
 ******************************************************************************/
void routes()
{
   auto route = Microsoft::WRL::Make<unda::Route>();
   check(route && route->changed.handle, "Route event");
   constexpr wchar_t headphones[] = L"headphones";
   route->id = static_cast<LPWSTR>(CoTaskMemAlloc(sizeof(headphones)));
   check(route->id != nullptr, "Allocate fake endpoint ID");
   std::memcpy(route->id, headphones, sizeof(headphones));
   const auto changed = [&route]
   { return WaitForSingleObject(route->changed.handle, 0) == WAIT_OBJECT_0; };
   route->OnDeviceAdded(L"speakers");
   route->OnDefaultDeviceChanged(eCapture, eMultimedia, nullptr);
   route->OnDefaultDeviceChanged(eRender, eCommunications, L"speakers");
   route->OnDefaultDeviceChanged(eRender, eMultimedia, headphones);
   route->OnDeviceRemoved(L"speakers");
   route->OnDeviceStateChanged(headphones, DEVICE_STATE_ACTIVE);
   route->OnPropertyValueChanged(headphones, {});
   check(!changed(), "Unrelated device interrupted playback");
   route->OnDefaultDeviceChanged(eRender, eMultimedia, L"speakers");
   check(changed(), "Fell back to speakers");
   route->OnDefaultDeviceChanged(eRender, eMultimedia, nullptr);
   check(changed(), "Missing default");
   route->OnDeviceRemoved(headphones);
   check(changed(), "Ignored removal");
   route->OnDeviceStateChanged(headphones, DEVICE_STATE_DISABLED);
   check(changed(), "Ignored disabled route");

   auto queue = std::make_unique<unda::Playback>();
   std::atomic<HRESULT> error{S_OK};
   std::array<float, 512> frames{};
   frames.fill(1);
   check(queue->push(frames), "Buffer");
   queue->volume(0.35f);
   for(const HRESULT hr : {E_ACCESSDENIED, HRESULT_FROM_WIN32(ERROR_NOT_FOUND), AUDCLNT_E_DEVICE_INVALIDATED})
   {
      queue->play();
      unda::finish_attempt(*queue, error, hr);
      queue->pause();
      check(error == hr && queue->state() == UNDA22_DEVICE_LOST, "Lost device error");
      queue->commit(queue->prepare(frames));
      check(queue->position() == 0 && frames.back() == 0, "Speaker fallback");
   }
   queue->play();
   queue->commit(queue->prepare(frames));
   check(queue->position() == 256 && frames.back() == 0.35f, "Retry changed the gain or transport");
}
}



/*******************************************************************************
 ** Default checks never open the device. Opt in to the physical endpoint run.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   routes();
   paused_route();
   unda22_player* player = nullptr;
   check(unda22_player_create_rate(UNDA22_PLAYER_ABI, &player, 22, 44100) == UNDA22_INVALID_ARGUMENT, "Unexpected rate");
   check(unda22_player_create_rate(UNDA22_PLAYER_ABI, &player, 22, 96000) == UNDA22_OK, "Reference player");
   check(snapshot(player).source_rate == 96000 && snapshot(player).mix_rate == 0, "Source follows inactive endpoint");
   std::array<float, 2> meter{1, 1};
   check(unda22_player_samples(player, 0, meter.data(), 1) == UNDA22_INVALID_ARGUMENT, "Partial stereo");
   check(unda22_player_samples(player, 1, meter.data(), 2) == UNDA22_PLAYER_UNAVAILABLE, "Leaked future");
   check(unda22_player_samples(player, 0, meter.data(), 2) == UNDA22_OK && meter[0] == 0 && meter[1] == 0, "Meter opening");
   if(argc == 2 && std::string_view(argv[1]) == "--muted-endpoint")
   {
      check(unda22_player_direct(player, UNDA22_HOLD) == UNDA22_OK, "Hold before play");
      endpoint(player, 96000);
   }
   check(unda22_player_destroy(&player) == UNDA22_OK, "Destroy reference");
   check(unda22_player_create(0, &player, 22) == UNDA22_INCOMPATIBLE_ABI, "Incompatible ABI");
   check(unda22_player_create(3, &player, 22) == UNDA22_INCOMPATIBLE_ABI, "Obsolete media policy");
   check(unda22_player_create(UNDA22_PLAYER_ABI, nullptr, 22) == UNDA22_INVALID_ARGUMENT, "Missing destination");
   check(unda22_player_destroy(nullptr) == UNDA22_INVALID_ARGUMENT, "Null owner");
   check(unda22_player_query(nullptr, nullptr) == UNDA22_INVALID_ARGUMENT, "Null snapshot");
   check(unda22_player_interrupt(nullptr) == UNDA22_INVALID_ARGUMENT, "Invalid suspend");
   check(unda22_player_resume(nullptr) == UNDA22_INVALID_ARGUMENT, "Invalid media resume");
   check(unda22_player_play(nullptr, 1) == UNDA22_INVALID_ARGUMENT, "Invalid player");
   check(unda22_player_volume(nullptr, 1) == UNDA22_INVALID_ARGUMENT, "Invalid volume target");
   check(unda22_player_create(UNDA22_PLAYER_ABI, &player, 22) == UNDA22_OK, "Create");
   check(unda22_player_create(UNDA22_PLAYER_ABI, &player, 22) == UNDA22_INVALID_ARGUMENT, "Occupied slot");
   check(unda22_player_query(player, nullptr) == UNDA22_INVALID_ARGUMENT, "Missing storage");
   check(unda22_player_volume(player, NAN) == UNDA22_INVALID_ARGUMENT, "Non-finite gain");
   check(unda22_player_volume(player, 1.1f) == UNDA22_INVALID_ARGUMENT, "Excess gain");
   check(unda22_player_volume(player, -0.1f) == UNDA22_INVALID_ARGUMENT, "Negative gain");
   check(unda22_player_direct(nullptr, UNDA22_MOVE) == UNDA22_INVALID_ARGUMENT, "Null direction");
   check(unda22_player_direct(player, 0) == UNDA22_INVALID_ARGUMENT, "Unknown direction");
   check(unda22_player_direct(player, UNDA22_HOLD) == UNDA22_OK, "Hold while paused");
   check(snapshot(player).pending == UNDA22_HOLD && !snapshot(player).held, "Premature hold");
   check(unda22_player_direct(player, UNDA22_MOVE) == UNDA22_OK && unda22_player_direct(player, UNDA22_HOLD) == UNDA22_OK, "Move and hold");
   check(snapshot(player).pending == UNDA22_MOVE, "Move priority");
   check(unda22_player_play(player, 2) == UNDA22_INVALID_ARGUMENT, "Invalid boolean");
   check(snapshot(player).state == UNDA22_PAUSED && snapshot(player).source_rate == 48000, "Unexpected startup");
   check(unda22_player_interrupt(player) == UNDA22_OK && snapshot(player).state == UNDA22_DEVICE_LOST, "Require deliberate play");
   if(argc == 2 && std::string_view(argv[1]) == "--muted-endpoint")
   {
      endpoint(player, 48000);
   }
   check(unda22_player_destroy(&player) == UNDA22_OK && !player, "Destroy");
   check(unda22_player_destroy(&player) == UNDA22_OK, "Idempotent destruction");
   std::puts("Windows player passed");
}
catch(const std::exception& error)
{
   std::fprintf(stderr, "%s\n", error.what());
   return EXIT_FAILURE;
}
