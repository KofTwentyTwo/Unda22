/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "arrangement.hpp"
#include "ensemble.hpp"
#include "master.hpp"
#include "rhythm.hpp"
#include "score.hpp"
#include "voices.hpp"

#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <exception>
#include <fstream>
#include <memory>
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



/*******************************************************************************
 ** The documented motif uses A3, E4 and F sharp before the shorter answer.
 ** Reject an out-of-key note and reserve the complete statement for bar 271.
 ******************************************************************************/
void score_examples()
{
   unda::Score score{22};
   const auto first = score.write(0, {});
   require(first.chord.bass == 38 && first.pluck[0] == 57 && first.pluck[3] == 64 && first.pluck[6] == 66, "Opening seed");
   require(first.pluck[10] == 61 && first.pluck[12] == 64 && first.lead[0] == 0, "Early answer");
   const auto second = score.write(1, {});
   require(second.pluck[2] == 61 && second.pluck[5] == 66 && second.pluck[8] == 64, "Second bar");
   require(unda::fit({57, 65, 66, 61, 64}, first.chord) < 0, "Rejected F natural");
   const unda::Chord constrained{38, first.chord.pad, {54, 61, 66, 68, 64}};
   require(unda::select_motif(constrained, {.theme = 1}, 0) == constrained.outline, "Fallback on rejected candidate");
   const auto arrival = score.write(270, {});
   require(arrival.lead[0] == 69 && arrival.lead[6] == 73 && arrival.lead[12] == 76, "Arrival");
   require(score.write(274, {}).lead[8] == 66, "Resolution");
   require(score.write(359, {}).chord.bass == 38 && score.write(360, {}).chord.bass == 35, "Bar 361 handoff");
   for(const auto seed : {22u, 23u, 80731u})
   {
      unda::Score performance{seed};
      for(uint64_t bar = 0; bar < 361; ++bar)
      {
         const auto line = performance.write(bar, {});
         require(std::find(line.chord.pad.begin(), line.chord.pad.end(), 64) != line.chord.pad.end(), "Lost E4");
         if(bar == 0 || bar == 82 || bar == 218 || bar == 270 || bar >= 359)
         {
            std::printf("seed=%u bar=%u bass=%d theme=%d pluck=", seed, static_cast<unsigned>(bar + 1), line.chord.bass, line.theme);
            for(auto note : line.pluck)
            {
               if(note != 0)
               {
                  std::printf("%d ", note);
               }
            }
            std::puts("");
         }
      }
   }
}



/*******************************************************************************
 ** Trace ten hours per seed without synthesizing PCM. Require a return after
 ** an absence and never replay the first twelve minutes at a section boundary.
 ******************************************************************************/
void long_form()
{
   for(unsigned seed : {22u, 23u, 80731u})
   {
      unda::Arrangement arrangement{seed};
      int away = 0;
      int recalls = 0;
      int repeated = 0;
      int arrivals = 0;
      int previous = -1;
      std::array<unda::Bar, 360> opening{};
      for(size_t i = 0; i < 18000; ++i)
      {
         const auto bar = arrangement.next();
         if(i < 360)
         {
            opening[i] = bar;
         }
         else
         {
            if(i == 360)
            {
               require(bar.chord.bass == 35, "Handoff root");
            }
            const auto& ref = opening[i % 360];
            repeated = bar.pluck == ref.pluck && bar.lead == ref.lead && bar.chord.bass == ref.chord.bass ? repeated + 1 : 0;
            require(repeated < 360, "Opening repeated");
            require(bar.energy > 0.12f && bar.energy < 0.99f && bar.chord.bass >= 28 && bar.chord.bass <= 38, "Arc bounds");
            require(std::find(bar.chord.pad.begin(), bar.chord.pad.end(), 64) != bar.chord.pad.end(), "Missing pedal");
            if(bar.theme == 0)
            {
               recalls += away > 64 ? 1 : 0;
               away = 0;
            }
            else
            {
               ++away;
            }
            if(bar.lead[0] != 0 && bar.lead[12] != 0 && previous != bar.lead[0])
            {
               ++arrivals;
               previous = bar.lead[0];
            }
         }
      }
      std::printf("seed=%u hours=10 recalls=%d changing lead phrases=%d\n", seed, recalls, arrivals);
      require(recalls > 8 && arrivals > 40, "Missing returns");
   }
   unda::Arrangement edited{22};
   unda::Arrangement untouched{22};
   for(int i = 0; i < 352; ++i)
   {
      edited.next();
      untouched.next();
   }
   edited.revise();
   for(int i = 0; i < 8; ++i)
   {
      const auto a = edited.next();
      const auto b = untouched.next();
      require(a.chord.bass == b.chord.bass && a.pluck == b.pluck, "Changed a committed phrase");
   }
   require(edited.next().theme != untouched.next().theme, "Edit did not reach future bars");
   unda::Arrangement late{22};
   unda::Arrangement reference{22};
   for(int i = 0; i < 48; ++i)
   {
      const auto expected = reference.next();
      const auto actual = late.next(i >= 32);
      if(i < 16)
      {
         require(expected.pluck == actual.pluck, "Rewrote queued bar");
      }
      if(i >= 16 && i < 32)
      {
         require(actual.chord.bass != 0 && actual.pluck[0] == 0 && actual.lead[0] == 0, "Late planner did not protect groove");
      }
      if(i == 32)
      {
         require(actual.pluck[0] != 0, "Score failed to resume");
      }
   }
}



/*******************************************************************************
 ** An idle room is silent. A single note must reach both returns, even
 ** after its input stops. A sustained overload cannot overrun the output.
 ******************************************************************************/
void space_and_headroom()
{
   auto master = std::make_unique<unda::Master>();
   const unda::Groove silent{0, 0, {}, 1};
   for(int i = 0; i < 48000; ++i)
   {
      const auto sample = master->process(silent, {});
      require(sample.left == 0 && sample.right == 0, "Silent input leaked");
   }
   double tail = 0;
   float peak = 0;
   for(int i = 0; i < 96000; ++i)
   {
      unda::VoicesMix note;
      if(i == 0)
      {
         note.melody.left = 0.4f;
      }
      const auto out = master->process(silent, note);
      if(i > 24000)
      {
         tail += out.right * out.right;
      }
   }
   require(tail > 0.0001, "No stereo answer");
   for(int i = 0; i < 48000; ++i)
   {
      const auto out = master->process({3, 2, {0.5f, 0.6f}, 1}, {{0.8f, 0.8f}, {0.7f, 0.7f}});
      peak = std::max({peak, std::abs(out.left), std::abs(out.right)});
      require(std::isfinite(out.left) && std::isfinite(out.right), "Invalid overload samples");
   }
   require(peak > 0.3f && peak < 0.88f, "Master overload");
}



/*******************************************************************************
 ** Compare the pre-master and processed buses over the most crowded arrival.
 ** The lead must remain audible when the pluck answers are thinned.
 ******************************************************************************/
void arrival_mix(bool capture)
{
   auto band = std::make_unique<unda::Ensemble>();
   unda::Score score{22};
   std::ofstream stems;
   if(capture)
   {
      stems.open("arrival.f32", std::ios::binary);
   }
   double energy = 0;
   for(uint64_t tick = 268ULL * 16; tick < 276ULL * 16; ++tick)
   {
      const unda::Pulse pulse{tick * 6000, tick, unda::choice(22, tick, unda::Lane::melody), unda::choice(22, tick, unda::Lane::rhythm), unda::choice(22, tick, unda::Lane::timbre)};
      band->start(pulse, score.write(tick / 16, {}));
      for(int i = 0; i < 6000; ++i)
      {
         const auto mix = band->next();
         const auto out = mix.master;
         require(std::isfinite(out.left) && std::isfinite(out.right) && std::max(std::abs(out.left), std::abs(out.right)) < 0.8f, "Dense peak");
         energy += out.left * out.left;
         if(capture)
         {
            const std::array<float, 4> row{mix.dry.left, mix.dry.right, out.left, out.right};
            stems.write(reinterpret_cast<const char*>(row.data()), sizeof(row));
         }
      }
   }
   require(energy > 1000, "No music at arrival");
   if(capture)
   {
      stems.close();
      require(stems.good(), "Cannot finish arrival stems");
   }
}



/*******************************************************************************
 ** Render the last two bars before a missed phrase and the next two after
 ** recovery with the same ensemble. Inspect every beat, including its tail.
 ******************************************************************************/
void late_handoff(bool capture)
{
   unda::Arrangement plan{22};
   auto ensemble = std::make_unique<unda::Ensemble>();
   std::ofstream stream;
   if(capture)
   {
      stream.open("handoff.f32", std::ios::binary);
   }
   for(uint64_t index = 0; index < 26; ++index)
   {
      const auto bar = plan.next(index >= 19);
      if(index < 14)
      {
         continue;
      }
      if(index >= 16 && index < 24)
      {
         require(bar.pluck == unda::Line{} && bar.lead == unda::Line{}, "Melody resumed mid-phrase");
      }
      if(index == 24)
      {
         require(bar.pluck[0] != 0, "Missed phrase boundary");
      }
      double energy = 0;
      for(uint64_t step = 0; step < 16; ++step)
      {
         const auto tick = index * 16 + step;
         const unda::Pulse pulse{tick * 6000, tick, unda::choice(22, tick, unda::Lane::melody), unda::choice(22, tick, unda::Lane::rhythm), unda::choice(22, tick, unda::Lane::timbre)};
         ensemble->start(pulse, bar);
         for(int i = 0; i < 6000; ++i)
         {
            const auto sample = ensemble->next().master;
            energy += sample.left * sample.left;
            if(capture)
            {
               const std::array<float, 2> pair{sample.left, sample.right};
               stream.write(reinterpret_cast<const char*>(pair.data()), sizeof(pair));
            }
         }
         if(step % 4 == 3)
         {
            require(energy > 20 && energy < 4000, "Gap or surge in recovery beat");
            energy = 0;
         }
      }
   }
   if(capture)
   {
      stream.close();
      require(stream.good(), "Cannot save handoff");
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
   late_handoff(capture);
   arrival_mix(capture);
   space_and_headroom();
   long_form();
   score_examples();
   melodic_voices(capture);
   std::puts("Music passed");
}
catch(const std::exception& failure)
{
   std::fprintf(stderr, "Fixture error: %s\n", failure.what());
   return EXIT_FAILURE;
}
