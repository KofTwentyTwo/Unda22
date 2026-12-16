/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "rhythm.hpp"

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
}



/*******************************************************************************
 ** Test the offline instruments with no audio endpoint or external files.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   const bool capture = argc == 2 && std::string_view(argv[1]) == "--capture";
   rhythm_section(capture);
   std::puts("Music passed");
}
catch(const std::exception& failure)
{
   std::fprintf(stderr, "Fixture error: %s\n", failure.what());
   return EXIT_FAILURE;
}
