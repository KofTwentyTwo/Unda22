/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "rhythm.hpp"
#include "voices.hpp"

#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <exception>
#include <fstream>
#include <string_view>

namespace
{
/*******************************************************************************
 ** Keep executable checks active with optimization enabled.
 ******************************************************************************/
void require(bool passed, const char* reason)
{
   if(!passed)
   {
      std::fprintf(stderr, "%s\n", reason);
      std::exit(EXIT_FAILURE);
   }
}



/*******************************************************************************
 ** Four opening chords, two bars each. Keep identical kicks across chords.
 ** The bass needs a pocket at the downbeat and a strong audible return.
 ******************************************************************************/
void rhythm_section(bool capture)
{
   constexpr std::array<int, 4> roots{38, 37, 30, 28};
   std::ofstream stems;
   if(capture)
   {
      stems.open("rhythm.f32", std::ios::binary);
      require(stems.good(), "Cannot open rhythm stems");
   }
   unda::Rhythm section;
   unda::Transport clock{22};
   double early = 0;
   double return_energy = 0;
   double drums = 0;
   float attack = 0;
   float peak = 0;
   for(uint32_t step = 0; step < 128; ++step)
   {
      auto onset = [&](const unda::Pulse& pulse, uint32_t)
      {
         section.start(roots[step / 32], pulse, 0.9f);
      };
      clock.advance(6000, onset);
      for(int i = 0; i < 6000; ++i)
      {
         const auto mix = section.next();
         if(capture)
         {
            const std::array<float, 4> row{mix.kick, mix.bass, mix.drums.left, mix.drums.right};
            stems.write(reinterpret_cast<const char*>(row.data()), sizeof(row));
         }
         const auto level = mix.kick + mix.bass + mix.drums.left;
         require(std::isfinite(level) && std::isfinite(mix.drums.right), "Nonfinite rhythm");
         peak = std::max(peak, std::abs(level));
         drums += mix.drums.left * mix.drums.left;
         if(step % 4 == 0 && i < 960)
         {
            early += mix.bass * mix.bass;
            if(i == 240)
            {
               if(step == 0)
               {
                  attack = mix.kick;
               }
               require(attack == mix.kick && std::abs(attack) > 0.02f, "Kick timing drift");
            }
         }
         if(step % 4 == 2 && i < 960)
         {
            return_energy += mix.bass * mix.bass;
         }
      }
   }
   if(capture)
   {
      stems.close();
      require(stems.good(), "Cannot finish rhythm stems");
   }
   std::printf("peak %.5f, bass RMS early %.6f, return %.6f\n", static_cast<double>(peak), std::sqrt(early / 30720), std::sqrt(return_energy / 30720));
   require(peak < 0.91f && drums > 2, "Rhythm headroom or percussion missing");
   require(return_energy > 50 && return_energy > 16 * early, "Bass recovery missing");
}



/*******************************************************************************
 ** Hold a shared E through two chords while the lead enters and withdraws.
 ** Verify the stereo voices survive mono summing and decay to actual silence.
 ******************************************************************************/
void melodic_voices(bool capture)
{
   std::ofstream stems;
   if(capture)
   {
      stems.open("voices.f32", std::ios::binary);
   }
   unda::Voices voices;
   double mono = 0;
   double side = 0;
   double lead = 0;
   float previous = 0;
   float jump = 0;
   for(int step = 0; step < 128; ++step)
   {
      if(step == 0)
      {
         voices.chord({50, 57, 61, 64, 66}, 0.2f);
      }
      if(step == 32)
      {
         voices.chord({49, 57, 59, 64, 69}, 0.95f);
      }
      if(step == 64)
      {
         voices.chord({}, 0.2f);
      }
      if(step < 64 && step % 8 == 3)
      {
         voices.strike({unda::Part::pluck, 64, 0.18f, 0.15f, 0.6f});
      }
      if(step == 32)
      {
         voices.strike({unda::Part::lead, 69, 0.13f, -0.1f, 0.9f});
      }
      for(int i = 0; i < 6000; ++i)
      {
         const auto bus = voices.next();
         const auto left = bus.pad.left + bus.melody.left;
         const auto right = bus.pad.right + bus.melody.right;
         if(capture)
         {
            const std::array<float, 4> row{bus.pad.left, bus.pad.right, bus.melody.left, bus.melody.right};
            stems.write(reinterpret_cast<const char*>(row.data()), sizeof(row));
         }
         require(std::isfinite(left) && std::isfinite(right), "Nonfinite voices");
         mono += (left + right) * (left + right);
         side += (left - right) * (left - right);
         jump = std::max(jump, std::abs(left - previous));
         previous = left;
         if(step == 33)
         {
            lead += bus.melody.left * bus.melody.left;
         }
         if(step > 112)
         {
            require(left == 0 && right == 0, "Voice did not finish");
         }
      }
   }
   std::printf("Dry mono to side energy ratio %.3f, largest sample change %.5f\n", mono / side, static_cast<double>(jump));
   unda::Voices full;
   const unda::Note quiet{unda::Part::pluck, 88, 0.012f, 0, 1};
   for(int i = 0; i < 48; ++i)
   {
      require(full.strike(quiet), "Unexpected polyphony limit");
   }
   require(!full.strike(quiet), "Overflow should preserve ringing voices");
   for(int i = 0; i < 144000; ++i)
   {
      full.next();
   }
   require(full.strike(quiet), "Ended slot not reusable");
   require(mono > side && side > 10 && lead > 1 && jump < 0.12f, "Stereo, envelope or lead failure");
   if(capture)
   {
      stems.close();
      require(stems.good(), "Cannot save dry voices");
   }
}
}



/*******************************************************************************
 ** Test the offline instruments with no audio endpoint or external files.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   const bool capture = argc == 2 && std::string_view(argv[1]) == "--capture";
   rhythm_section(capture);
   melodic_voices(capture);
   std::puts("Music passed");
}
catch(const std::exception& failure)
{
   std::fprintf(stderr, "Fixture error: %s\n", failure.what());
   return EXIT_FAILURE;
}
