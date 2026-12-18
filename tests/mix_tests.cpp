/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "route.hpp"

#include <audioclient.h>
#include <wrl/client.h>

#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <string_view>
#include <thread>
#include <vector>

namespace
{
using Microsoft::WRL::ComPtr;
using Clock = std::chrono::steady_clock;
constexpr uint32_t seconds_to_render = 2;
constexpr uint32_t initial_blocks = 8;



/*******************************************************************************
 ** Keep the block duration and eight-block startup reserve identical at both rates.
 ******************************************************************************/
uint32_t block_frames(const unda::Playback& queue)
{
   return 1024 * (queue.rate / UNDA22_SAMPLE_RATE);
}



/*******************************************************************************
 ** Keep the diagnostics independent of Windows account and device identifiers.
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
 ** Find an active stereo mixer without ever changing the user's default.
 ******************************************************************************/
ComPtr<IAudioClient> choose(uint32_t rate)
{
   ComPtr<IMMDeviceEnumerator> devices;
   ComPtr<IMMDeviceCollection> outputs;
   UINT count = 0;
   check(SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&devices))), "Device enumerator");
   check(SUCCEEDED(devices->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &outputs)) && SUCCEEDED(outputs->GetCount(&count)), "Outputs");
   for(UINT i = 0; i < count; ++i)
   {
      ComPtr<IMMDevice> device;
      ComPtr<IAudioClient> client;
      WAVEFORMATEX* mix = nullptr;
      if(FAILED(outputs->Item(i, &device))
         || FAILED(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(client.GetAddressOf())))
         || FAILED(client->GetMixFormat(&mix)))
      {
         continue;
      }
      const bool selected = mix->nSamplesPerSec == rate && mix->nChannels == 2;
      CoTaskMemFree(mix);
      if(selected)
      {
         return client;
      }
   }
   return {};
}



/*******************************************************************************
 ** Compute the independent one-shot rendering before measuring active playback.
 ******************************************************************************/
std::vector<float> offline(unda22_rate source)
{
   unda22_engine* engine = nullptr;
   const uint32_t duration = seconds_to_render * source.hz;
   std::vector<float> reference(static_cast<size_t>(duration) * 2);
   check(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK && unda22_start_rate(engine, 22, source) == UNDA22_OK, "Reference engine");
   check(unda22_render(engine, reference.data(), reference.size(), duration) == UNDA22_OK, "Reference render");
   check(unda22_destroy(&engine) == UNDA22_OK, "Reference shutdown");
   return reference;
}



/*******************************************************************************
 ** Keep just a fraction of the performance queued. Playback must consume
 ** earlier packets before the worker can synthesize the rest of the piece.
 ******************************************************************************/
void produce(const std::stop_token& stop, unda::Playback& queue)
{
   unda22_engine* engine = nullptr;
   check(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK && unda22_start_rate(engine, 22, {queue.rate}) == UNDA22_OK, "Live engine");
   std::array<float, 4096> storage{};
   const uint32_t duration = seconds_to_render * queue.rate;
   const uint32_t block = block_frames(queue);
   for(uint32_t position = 0; position < duration && !stop.stop_requested(); position += block)
   {
      while(queue.available() >= initial_blocks * block && !stop.stop_requested())
      {
         std::this_thread::sleep_for(std::chrono::milliseconds(2));
      }
      const auto frames = std::min(block, duration - position);
      const auto samples = std::span{storage}.first(frames * 2ULL);
      check(unda22_render(engine, samples.data(), samples.size(), frames) == UNDA22_OK && queue.push(samples), "Live render");
   }
   check(unda22_destroy(&engine) == UNDA22_OK, "Live shutdown");
}



/*******************************************************************************
 ** Measure CPU time during the live interval, excluding reference synthesis.
 ******************************************************************************/
uint64_t cpu_ticks()
{
   FILETIME created{}, exited{}, kernel{}, user{};
   check(GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user) != 0, "Process CPU");
   const auto ticks = [](FILETIME time)
   { return (static_cast<uint64_t>(time.dwHighDateTime) << 32) | time.dwLowDateTime; };
   return ticks(kernel) + ticks(user);
}



/*******************************************************************************
 ** Compare a private packet before conversion. The device only receives silence.
 ******************************************************************************/
void submit(unda::Playback& queue, IAudioRenderClient& render, std::span<float> scratch,
            std::span<const float> reference, UINT32 frames)
{
   const size_t offset = queue.position() * 2;
   const auto output = scratch.first(static_cast<size_t>(frames) * 2);
   const auto packet = queue.prepare(output);
   check(packet.frames == frames && !packet.starved, "Starved player packet");
   const size_t ramp = static_cast<size_t>(queue.rate / 200) * UNDA22_CHANNELS;
   const size_t skip = offset >= ramp ? 0 : std::min(ramp - offset, output.size());
   check(std::ranges::equal(output.subspan(skip), reference.subspan(offset + skip, output.size() - skip)), "Pre-conversion sample mismatch");
   BYTE* silence = nullptr;
   check(SUCCEEDED(render.GetBuffer(frames, &silence)), "Reserve silent buffer");
   check(SUCCEEDED(render.ReleaseBuffer(frames, AUDCLNT_BUFFERFLAGS_SILENT)), "Release silent buffer");
   queue.commit(packet);
}



/*******************************************************************************
 ** Exercise the same source format and shared-mode conversion flags as the player.
 ******************************************************************************/
void exercise(uint32_t mix, unda22_rate source)
{
   auto queue = std::make_unique<unda::Playback>(source.hz);
   const auto duration = seconds_to_render * source.hz;
   const auto reserve = initial_blocks * block_frames(*queue);
   const auto reference = offline(source);
   unda::Event ready;
   auto client = choose(mix);
   check(ready.handle && client, "Requested Windows stereo mix is unavailable");
   const DWORD flags = AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY | AUDCLNT_STREAMFLAGS_NOPERSIST;
   const WAVEFORMATEX format{WAVE_FORMAT_IEEE_FLOAT, 2, queue->rate, queue->rate * 8, 8, 32, 0};
   check(SUCCEEDED(client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, 300000, 0, &format, nullptr)), "Shared stream");
   ComPtr<IAudioRenderClient> render;
   UINT32 size = 0;
   REFERENCE_TIME latency = 0;
   check(SUCCEEDED(client->GetBufferSize(&size)) && size > 0 && size < duration, "Bounded endpoint buffer");
   check(SUCCEEDED(client->GetStreamLatency(&latency)) && latency >= 0, "Stream latency");
   check(SUCCEEDED(client->SetEventHandle(ready.handle)) && SUCCEEDED(client->GetService(IID_PPV_ARGS(&render))), "Render client");
   std::vector<float> scratch(static_cast<size_t>(size) * 2);
   check(size <= reserve, "Unsupported startup buffer");
   queue->volume(1);
   queue->play();
   std::jthread producer(produce, std::ref(*queue));
   while(queue->available() < reserve)
   {
      std::this_thread::sleep_for(std::chrono::milliseconds(1));
   }
   submit(*queue, *render.Get(), scratch, reference, size);
   const auto cpu = cpu_ticks();
   const auto running = Clock::now();
   check(SUCCEEDED(client->Start()), "Start");
   unsigned packets = 1;
   double first = 0;
   while(queue->position() < duration)
   {
      check(WaitForSingleObject(ready.handle, 1500) == WAIT_OBJECT_0, "Endpoint callback timeout");
      UINT32 padding = 0;
      check(SUCCEEDED(client->GetCurrentPadding(&padding)) && padding <= size, "Device padding");
      if(padding != size)
      {
         if(packets == 1)
         {
            first = std::chrono::duration<double, std::milli>(Clock::now() - running).count();
         }
         const auto left = static_cast<UINT32>(duration - queue->position());
         submit(*queue, *render.Get(), scratch, reference, std::min(size - padding, left));
         ++packets;
      }
   }
   for(;;)
   {
      UINT32 pending = 0;
      check(SUCCEEDED(client->GetCurrentPadding(&pending)), "Drain padding");
      if(!pending)
      {
         break;
      }
      check(WaitForSingleObject(ready.handle, 1500) == WAIT_OBJECT_0, "Drain timeout");
   }
   check(SUCCEEDED(client->Stop()), "Stop");
   const double seconds = std::chrono::duration<double>(Clock::now() - running).count();
   const double percent = static_cast<double>(cpu_ticks() - cpu) / (100000.0 * seconds * GetActiveProcessorCount(ALL_PROCESSOR_GROUPS));
   std::printf("source %u Hz, mix %u Hz, %llu frames, %u packets, %.3f s, first refill %.3f ms, reported latency %.2f ms, process CPU %.3f%%, queue underruns %llu\n",
               queue->rate, mix, queue->position(), packets, seconds, first, static_cast<double>(latency) / 10000.0, percent, queue->underruns());
   check(queue->underruns() == 0 && queue->position() == duration && seconds > 1.8 && seconds < 2.25, "Invalid endpoint timing");
}
}



/*******************************************************************************
 ** Keep each combination independent. Missing hardware is a failure.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   check(argc == 3, "Pass a Windows mix rate and a synthesis rate");
   const std::string_view requested(argv[1]);
   const std::string_view source(argv[2]);
   check(requested == "44100" || requested == "48000" || requested == "96000", "Invalid mix rate");
   check(source == "48000" || source == "96000", "Invalid source rate");
   check(SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED)), "COM initialization");
   const uint32_t higher = requested == "96000" ? 96000U : 48000U;
   exercise(requested == "44100" ? 44100U : higher, {source == "96000" ? UNDA22_REFERENCE_RATE : UNDA22_SAMPLE_RATE});
   CoUninitialize();
   return EXIT_SUCCESS;
}
catch(...)
{
   std::fprintf(stderr, "Unable to complete endpoint comparison.\n");
   return EXIT_FAILURE;
}
