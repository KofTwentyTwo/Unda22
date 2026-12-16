/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "transport.hpp"

#include <array>
#include <cinttypes>
#include <cstdio>
#include <cstdlib>

namespace
{
/*******************************************************************************
 ** Verify the absolute sample grid against a full minute and a day at 123 BPM.
 ** A rounded per-step increment loses more than a frame in the first bar.
 ******************************************************************************/
void fractional_beats()
{
   unda::Transport clock{80731, unda::Tempo{123}};
   uint64_t count = 0;
   auto inspect = [&](const unda::Pulse& pulse, uint32_t offset)
   {
      if(pulse.tick != count || pulse.frame != clock.position() + offset
         || (count == 1 && pulse.frame != 5853)
         || (count == 492 && pulse.frame != 2880000)
         || (count == 708480 && pulse.frame != 4147200000ULL))
      {
         std::exit(EXIT_FAILURE);
      }
      ++count;
   };
   clock.advance(4147200000U, inspect);
   if(count != 708480)
   {
      std::exit(EXIT_FAILURE);
   }
   clock.advance(1, inspect);
   if(count != 708481)
   {
      std::exit(EXIT_FAILURE);
   }
}



/*******************************************************************************
 ** Compare every scheduling decision across two eight-bar boundaries, with
 ** a block ending exactly at the second boundary and a zero-length read.
 ******************************************************************************/
void replay()
{
   constexpr uint32_t length = 16 * 96000 + 1;
   std::array<unda::Pulse, 257> reference{};
   unda::Transport clock{22};
   size_t total = 0;
   auto record = [&](const unda::Pulse& pulse, uint32_t offset)
   {
      if(total >= reference.size() || offset != total * 6000 || pulse.bar() != total / 16
         || pulse.beat() != total / 4 % 4 || pulse.step() != total % 16)
      {
         std::exit(EXIT_FAILURE);
      }
      reference[total++] = pulse;
   };
   clock.advance(length, record);
   if(total != reference.size())
   {
      std::exit(EXIT_FAILURE);
   }
   const auto& boundary = reference[128];
   if(boundary.melody != 3151194514u || boundary.rhythm != 2866873196u || boundary.timbre != 1734931351u)
   {
      std::exit(EXIT_FAILURE);
   }
   for(const uint64_t seed : {22ULL, 23ULL, 22ULL})
   {
      clock.restart(seed);
      size_t index = 0;
      auto compare = [&](const unda::Pulse& pulse, uint32_t offset)
      {
         const auto& other = reference.at(index++);
         if(clock.position() + offset != other.frame || pulse.tick != other.tick
            || (seed == 22 && pulse != other)
            || (seed == 23 && (pulse.melody == other.melody || pulse.rhythm == other.rhythm || pulse.timbre == other.timbre)))
         {
            std::exit(EXIT_FAILURE);
         }
         if(pulse.tick % 128 == 0)
         {
            std::printf("engine=%u content=%u seed=%" PRIu64 " frame=%" PRIu64 " bar=%" PRIu64 " melody=%u rhythm=%u timbre=%u\n",
                        unda::engine_revision, unda::content_revision, seed, pulse.frame, pulse.bar(), pulse.melody, pulse.rhythm, pulse.timbre);
         }
      };
      clock.advance(0, compare);
      while(clock.position() < length - 1)
      {
         clock.advance(std::min(257u, length - 1 - static_cast<uint32_t>(clock.position())), compare);
      }
      clock.advance(1, compare);
      if(index != total)
      {
         std::exit(EXIT_FAILURE);
      }
   }
}
}



/*******************************************************************************
 ** Exercise the same scheduling interface used by the renderer.
 ******************************************************************************/
int main()
{
   fractional_beats();
   replay();
   std::puts("Transport passed");
}
