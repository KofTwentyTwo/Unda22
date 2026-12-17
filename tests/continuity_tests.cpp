/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/player.h>

#include <windows.h>

#include <psapi.h>

#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <stdexcept>
#include <string_view>
#include <thread>

namespace
{
using Clock = std::chrono::steady_clock;



/*******************************************************************************
 ** Reject partial samples. Even a muted test must advance the real music clock.
 ******************************************************************************/
void check(bool ok, const char* message)
{
   if(!ok)
   {
      throw std::runtime_error(message);
   }
}



/*******************************************************************************
 ** Measure process time in 100 ns units and normalize against the whole workstation.
 ******************************************************************************/
uint64_t process_ticks()
{
   FILETIME created{}, exited{}, kernel{}, user{};
   check(GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user) != 0, "Missing process times");
   const auto ticks = [](FILETIME time)
   { return (static_cast<uint64_t>(time.dwHighDateTime) << 32) | time.dwLowDateTime; };
   return ticks(kernel) + ticks(user);
}



/*******************************************************************************
 ** Require both queue acknowledgement and the expected physical playback state.
 ******************************************************************************/
unda22_playback_info observe(const unda22_player* player)
{
   unda22_playback_info info{};
   check(unda22_player_query(player, &info) == UNDA22_OK, "Missing endpoint snapshot");
   check(info.state == UNDA22_PLAYING && info.device_error == 0, "Endpoint interrupted. Record separately and start a new run.");
   return info;
}



/*******************************************************************************
 ** Wall clock, CPU and memory counters are read outside the two realtime workers.
 ******************************************************************************/
struct Trace
{
   const uint64_t cpu_start = process_ticks();
   const Clock::time_point start = Clock::now();
   const uint64_t first;
   uint64_t last = 0;
   SIZE_T warm_bytes = 0;
   DWORD warm_handles = 0;



   /*******************************************************************************
    ** Emit one row per interval and flush so a failed run retains prior measurements.
    ******************************************************************************/
   void sample(const unda22_playback_info& info, int second)
   {
      PROCESS_MEMORY_COUNTERS_EX memory{};
      DWORD handles = 0;
      check(GetProcessMemoryInfo(GetCurrentProcess(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&memory), sizeof(memory)) != 0, "Missing private byte count");
      check(GetProcessHandleCount(GetCurrentProcess(), &handles) != 0, "Missing handle count");
      const double elapsed = std::chrono::duration<double>(Clock::now() - start).count();
      const double cpu = static_cast<double>(process_ticks() - cpu_start) / (100000.0 * elapsed * GetActiveProcessorCount(ALL_PROCESSOR_GROUPS));
      const double drift = static_cast<double>(info.position - first) / static_cast<double>(UNDA22_REFERENCE_RATE) - elapsed;
      std::printf("%.3f,%llu,%u,%llu,%llu,%u,%u,%zu,%lu,%.4f,%.4f\n", elapsed, info.position, info.mix_rate, info.underruns, info.late_renders, info.held, info.pending, memory.PrivateUsage, handles, cpu, drift);
      std::fflush(stdout);
      check(info.active && info.position > last && info.underruns == 0 && info.source_rate == UNDA22_REFERENCE_RATE, "Interrupted playback or underrun");
      check(std::abs(drift) < 0.25 + elapsed * 0.0005, "Music clock drifted or stopped");
      check(memory.PrivateUsage < 512ULL * 1024 * 1024, "Audio memory budget exceeded");
      check(cpu < 2, "Audio CPU budget exceeded");
      last = info.position;
      if(second == 60)
      {
         warm_bytes = memory.PrivateUsage;
         warm_handles = handles;
      }
      if(second > 60)
      {
         check(memory.PrivateUsage <= warm_bytes + 16ULL * 1024 * 1024 && handles <= warm_handles + 8, "Resource growth after warm-up");
      }
   }
};



/*******************************************************************************
 ** Exercise a real hold and move every minute. Never resume after an endpoint change.
 ******************************************************************************/
void run(unda22_player* player, int duration)
{
   check(unda22_player_volume(player, 0) == UNDA22_OK, "Mute failed");
   check(unda22_player_play(player, 1) == UNDA22_OK, "Playback failed");
   for(int i = 0; i < 500 && !observe(player).active; ++i)
   {
      std::this_thread::sleep_for(std::chrono::milliseconds(10));
   }
   const auto initial = observe(player);
   check(initial.active && initial.mix_rate, "No active audio device");
   Trace trace{.first = initial.position};
   std::puts("elapsed,frames,mixHz,underruns,late,held,pending,privateBytes,handles,cpuPercent,driftSeconds");
   for(int second = 0; second <= duration; second += 5)
   {
      std::this_thread::sleep_until(trace.start + std::chrono::seconds(second));
      const auto info = observe(player);
      if(second != 0)
      {
         trace.sample(info, second);
      }
      const int phase = second % 60;
      if(phase == 25 || phase == 55)
      {
         check(!info.pending && (info.held != 0) == (phase == 25), "Phrase request did not reach the endpoint");
      }
      if(second != duration && (phase == 0 || phase == 30))
      {
         check(unda22_player_direct(player, phase == 0 ? UNDA22_HOLD : UNDA22_MOVE) == UNDA22_OK, "Phrase request failed");
      }
   }
}
}



/*******************************************************************************
 ** Only explicitly selected CTest presets open this device for an extended run.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   check(argc == 2, "Choose a continuity preset");
   const std::string_view requested(argv[1]);
   check(requested == "65" || requested == "28800" || requested == "86400", "Invalid test duration");
   unda22_player* raw = nullptr;
   check(unda22_player_create_rate(UNDA22_PLAYER_ABI, &raw, 22, UNDA22_REFERENCE_RATE) == UNDA22_OK, "Cannot create player");
   const auto release = [](unda22_player* player)
   { unda22_player_destroy(&player); };
   const std::unique_ptr<unda22_player, decltype(release)> player(raw, release);
   run(player.get(), requested == "65" ? 65 : (requested == "28800" ? 28800 : 86400));
}
catch(const std::exception& error)
{
   std::fprintf(stderr, "%s\n", error.what());
   return EXIT_FAILURE;
}
