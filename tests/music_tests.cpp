/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "arrangement.hpp"
#include "ensemble.hpp"
#include "groove.hpp"
#include "master.hpp"
#include "rhythm.hpp"
#include "score.hpp"
#include "voices.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <exception>
#include <fstream>
#include <memory>
#include <span>
#include <string_view>
#include <vector>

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
 ** Keep the groove under sparse calls, then return to the written lead.
 ******************************************************************************/
void spare_replies()
{
   unda::PhraseControl flow(22);
   unda::PhraseControl take(22);
   unsigned removed = 0;
   for(unsigned i = 0; i < 360; ++i)
   {
      if(i == 1 || i == 275)
      {
         take.request(i == 1 ? UNDA22_MODE_LESS_MELODY : UNDA22_MODE_FLOW);
      }
      const auto original = flow.next();
      const auto bar = take.next();
      require(bar.chord.pad == original.chord.pad && bar.chord.bass == original.chord.bass && bar.pluck == original.pluck, "Lost accompaniment");
      if(i && i < 275)
      {
         require(bar.lead == unda::Line{original.lead[0]}, "Extra lead reply");
         removed += bar.lead != original.lead;
      }
      else
      {
         require(bar.lead == original.lead, "Did not restore Flow");
      }
   }
   require(removed > 30, "Too few replies removed");
   for(const auto exit : {UNDA22_MOVE, UNDA22_FLOW})
   {
      take.request(UNDA22_HOLD);
      take.request(UNDA22_MODE_DEEP_FOCUS);
      require(!take.next().focused, "Mode changed on the hold cue");
      take.request(UNDA22_MODE_LESS_MELODY);
      require(!take.next().focused, "Mode changed during a hold");
      take.request(exit);
      const auto released = take.next();
      require(released.focused && released.lead == unda::Line{released.lead[0]}, "Lost queued replacement");
      take.request(UNDA22_MODE_FLOW);
      require(!take.next().focused, "Reapplied a delivered mode");
   }
}



/*******************************************************************************
 ** Verify the written lead returns intact after leaving Deep Focus.
 ******************************************************************************/
void reversible_focus()
{
   unda::PhraseControl original(22);
   unda::PhraseControl take(22);
   unsigned removed = 0;
   unsigned restored = 0;
   for(unsigned i = 0; i < 320; ++i)
   {
      if(i == 59 || i == 275)
      {
         take.request(i == 59 ? UNDA22_MODE_DEEP_FOCUS : UNDA22_MODE_FLOW);
      }
      const auto bar = original.next();
      const auto heard = take.next();
      require(heard.chord.bass == bar.chord.bass && heard.chord.pad == bar.chord.pad && heard.energy == bar.energy && heard.pluck == bar.pluck, "Focus moved the groove");
      if(i == 270)
      {
         require(heard.lead[0] == 69 && !heard.lead[6] && heard.lead[12] == 76, "Lost the contour of the lead");
      }
      if(i == 274)
      {
         require(heard.lead[0] == 68 && heard.lead[8] == 66, "Lost the final F sharp");
      }
      for(size_t step = 0; step < bar.lead.size(); ++step)
      {
         if(i >= 59 && i < 275)
         {
            require(!heard.upper_lead(step) && (!heard.lead[step] || heard.lead[step] == bar.lead[step]), "Focus rewrote a pitch");
            removed += heard.lead[step] != bar.lead[step];
         }
         else
         {
            require(heard.lead[step] == bar.lead[step], "Flow lost its written answer");
            restored += i >= 275 && heard.lead[step] != 0;
         }
      }
   }
   require(removed && restored, "Missing focus or return passage");
}



/*******************************************************************************
 ** Widen samples before multiplication so the square retains double precision.
 ******************************************************************************/
constexpr double square(double sample) noexcept
{
   return sample * sample;
}



/*******************************************************************************
 ** Start two identical ensembles just before the crest. Compare the same
 ** written bars with and without focus, allowing tails to ring on return.
 ******************************************************************************/
template <int Scale>
void focus_level(uint32_t mode)
{
   auto reference = std::make_unique<unda::Ensemble<Scale>>();
   auto switched = std::make_unique<unda::Ensemble<Scale>>();
   unda::PhraseControl flow(22);
   unda::PhraseControl take(22);
   constexpr uint32_t frames = 6000 * Scale;
   for(uint64_t bar = 0; bar < 277; ++bar)
   {
      if(bar == 270 || bar == 275)
      {
         take.request(bar == 270 ? mode : UNDA22_MODE_FLOW);
      }
      const auto written = flow.next();
      const auto heard = take.next();
      if(bar < 269)
      {
         continue;
      }
      double baseline = 0;
      double power = 0;
      double difference = 0;
      for(uint64_t tick = bar * 16; tick < (bar + 1) * 16; ++tick)
      {
         const unda::Pulse pulse{tick * frames, tick, unda::choice(22, tick, unda::Lane::melody), unda::choice(22, tick, unda::Lane::rhythm), unda::choice(22, tick, unda::Lane::timbre)};
         reference->start(pulse, written);
         switched->start(pulse, heard);
         for(uint32_t frame = 0; frame < frames; ++frame)
         {
            const auto normal = reference->next().master;
            const auto actual = switched->next().master;
            require(std::max(std::abs(actual.left), std::abs(actual.right)) < 0.9f, "Focus peak");
            baseline += square(normal.left) + square(normal.right);
            power += square(actual.left) + square(actual.right);
            const double left = normal.left - actual.left;
            const double right = normal.right - actual.right;
            difference += square(left) + square(right);
         }
      }
      const double level = 10 * std::log10(power / baseline);
      std::printf("mode=%u rate=%u bar=%llu level_delta_db=%.3f\n", mode, 48000u * Scale, static_cast<unsigned long long>(bar), level);
      require(std::abs(level) < 1, "Level jump entering or leaving focus");
      require(bar != 269 || difference == 0, "Focus leaked into the previous bar");
      require(bar != 270 || difference > 0.001 * baseline, "No audible focus change at arrival");
      require(bar != 276 || difference < 0.0001 * baseline, "Flow did not settle back to the reference");
   }
}



/*******************************************************************************
 ** Seed 22 plays A, C sharp and E on bar 60, then rests for three bars.
 ** Changing the mode during those rests must preserve the actual call.
 ******************************************************************************/
void mid_phrase_cues()
{
   for(const auto mode : {UNDA22_MODE_FLOW, UNDA22_MODE_DEEP_FOCUS, UNDA22_MODE_LESS_MELODY})
   {
      unda::PhraseControl music(22);
      music.request(mode);
      for(int i = 0; i < 60; ++i)
      {
         static_cast<void>(music.next());
      }
      const auto call = music.next();
      const auto pitches = music.cue() & 0xfff00u;
      require(call.lead[0] == 69 && pitches != 0, "Missing opening A");
      for(const auto change : {UNDA22_MODE_LESS_MELODY, UNDA22_MODE_FLOW, UNDA22_MODE_DEEP_FOCUS})
      {
         music.request(change);
         require(music.next().lead == unda::Line{}, "Unexpected reply during the rest");
         require((music.cue() & 0xfff00u) == pitches, "Mode rewrote a previous call");
      }
      const auto forecast = music.cue() >> 32;
      static_cast<void>(music.next());
      require(static_cast<uint32_t>(music.cue()) == forecast, "Mode left a stale forecast");
   }
}



/*******************************************************************************
 ** Check written passages, a held loop across its seam, release and Move.
 ** The echo cancels the previous forecast until a whole passage is available.
 ******************************************************************************/
void listening_cues()
{
   unda::PhraseControl music(22);
   for(const auto action : {UNDA22_CONTINUE, UNDA22_HOLD, UNDA22_FLOW, UNDA22_MOVE})
   {
      if(action == UNDA22_HOLD || action == UNDA22_MOVE)
      {
         music.request(UNDA22_HOLD);
         static_cast<void>(music.next());
         require(music.cue() == 0, "A hold kept the old forecast");
      }
      if(action == UNDA22_FLOW || action == UNDA22_MOVE)
      {
         music.request(action);
      }
      uint32_t expected = 0;
      const int sections = action == UNDA22_HOLD ? 8 : 225;
      for(int section = 0; section < sections; ++section)
      {
         std::array<unda::Bar, 4> bars;
         bars.front() = music.next();
         const auto cue = music.cue();
         const auto word = static_cast<uint32_t>(cue);
         require(section == 0 || expected == word, "A four-bar forecast did not materialize");
         expected = static_cast<uint32_t>(cue >> 32);
         require(expected != 0, "Missing continuation");
         for(size_t i = 1; i < bars.size(); ++i)
         {
            bars[i] = music.next();
            require(music.cue() == cue, "Notes changed inside a passage");
         }
         require(static_cast<int>(word & 15) == bars[0].chord.bass % 12 + 1, "First bass");
         require(static_cast<int>((word >> 4) & 15) == bars[2].chord.bass % 12 + 1, "Second bass");
         const auto leads = std::count_if(bars.begin(), bars.end(), [](const auto& bar)
                                          { return bar.lead != unda::Line{}; });
         require(((word >> 22) & 1) == (leads > 0) && ((word >> 23) & 1) == (leads > 1), "Lead count");
         require(((word >> 27) & 3) == unda::subdivisions(bars[0].energy), "Percussion density");
         require((word >> 29) == static_cast<uint32_t>(bars[0].energy * 8), "Build contour");
         uint32_t notes = 0;
         unsigned int shift = 0;
         for(const auto& bar : bars)
         {
            for(const auto midi : leads ? bar.lead : bar.pluck)
            {
               if(midi && shift < 12)
               {
                  notes |= static_cast<uint32_t>(midi % 12 + 1) << shift;
                  shift += 4;
               }
            }
         }
         require(((word >> 8) & 4095) == notes, "Invented foreground pitches");
      }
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
         drums += square(mix.drums.left);
         if(step % 4 == 0 && i < 960)
         {
            early += square(mix.bass);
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
            return_energy += square(mix.bass);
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
         mono += square(static_cast<double>(left) + right);
         side += square(static_cast<double>(left) - right);
         jump = std::max(jump, std::abs(left - previous));
         previous = left;
         if(step == 33)
         {
            lead += square(bus.melody.left);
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
 ** Pluck ornaments and dynamics alone must not disguise a repeated passage.
 ******************************************************************************/
struct Passage
{
   unsigned seed;
   size_t bar;
   std::span<const unda::Bar> music;



   /*******************************************************************************
    ** Compare notes at the same sixteenth-note offsets, including rests.
    ******************************************************************************/
   bool repeats(const Passage& earlier) const
   {
      return std::ranges::equal(music, earlier.music, [](const auto& a, const auto& b)
                                { return a.chord.bass == b.chord.bass && a.chord.pad == b.chord.pad && a.lead == b.lead; });
   }
};



/*******************************************************************************
 ** Play the three one-hour study scores in Flow. After the written opening,
 ** compare eight phrases at each boundary with all earlier passages, including
 ** shifted repeats in the same take. The backing scores outlive their spans.
 ******************************************************************************/
void listening_study()
{
   constexpr std::array seeds{22u, 271828u, 590477u};
   constexpr size_t bars_per_minute = 30;
   constexpr size_t opening = 12 * bars_per_minute;
   constexpr size_t phrase = 8;
   constexpr size_t window = 8 * phrase;
   std::array<std::vector<unda::Bar>, seeds.size()> takes;
   std::vector<Passage> history;
   for(size_t i = 0; i < seeds.size(); ++i)
   {
      unda::PhraseControl flow{seeds[i]};
      takes[i].resize(60 * bars_per_minute);
      std::ranges::generate(takes[i], [&flow]
                            { return flow.next(); });
      size_t replies = 0;
      for(size_t bar = opening + 4; bar < takes[i].size(); bar += phrase)
      {
         const auto& response = takes[i][bar];
         require((response.pluck[2] || response.pluck[4]) && !response.pluck[3], "Missing displaced pluck");
         if(response.lead[0])
         {
            require(response.lead[response.pluck[2] ? 8 : 5] && !response.lead[6], "Missing displaced answer");
            ++replies;
         }
      }
      require(replies > 80, "Too few returning themes");
      const auto previous = history.size();
      for(size_t start = opening; start + window <= takes[i].size(); start += phrase)
      {
         const Passage current{seeds[i], start + 1, std::span{takes[i]}.subspan(start, window)};
         const auto match = std::ranges::find_if(history, [&](const auto& earlier)
                                                 { return current.repeats(earlier); });
         if(match != history.end())
         {
            std::fprintf(stderr, "Repeated harmony and lead at seed %u bar %zu and seed %u bar %zu\n", match->seed, match->bar, current.seed, current.bar);
            std::exit(EXIT_FAILURE);
         }
         history.push_back(current);
      }
      require(history.size() - previous == 173, "Incomplete listening hour");
      std::printf("seed=%u study windows=%zu bars=%zu\n", seeds[i], history.size() - previous, window);
   }

   // A copied passage with a thinner pluck still repeats. A new final note must count.
   const auto& original = history.back();
   std::vector<unda::Bar> copy(original.music.begin(), original.music.end());
   const Passage replay{original.seed, original.bar, copy};
   copy.front().pluck = {};
   copy.front().energy = 0;
   require(original.repeats(replay), "Ornaments masked a repeat");
   copy.back().lead.back() = copy.back().lead.back() == 0 ? 69 : 0;
   require(!original.repeats(replay), "Missed the final lead step");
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
   auto master = std::make_unique<unda::Master<>>();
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
         tail += square(out.right);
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
   auto band = std::make_unique<unda::Ensemble<>>();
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
         energy += square(out.left);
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
   auto ensemble = std::make_unique<unda::Ensemble<>>();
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
            energy += square(sample.left);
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



/*******************************************************************************
 ** Try all eight entry points during the opening, build, crest and later arcs.
 ** A new theme alone cannot prove that a listener hears a different line.
 ******************************************************************************/
void direction_contrast()
{
   for(const auto seed : {0ULL, 22ULL, 712ULL, UINT64_MAX})
   {
      unda::PhraseControl flow(seed);
      auto previous = flow.next();
      for(int i = 1; i < 512; ++i)
      {
         auto stay = flow;
         auto move = flow;
         const auto natural = flow.next();
         stay.request(UNDA22_HOLD);
         move.request(UNDA22_MOVE);
         const auto echo = stay.next();
         const auto lift = move.next();
         require(echo.chord.pad == previous.chord.pad && echo.chord.bass == previous.chord.bass && echo.energy == previous.energy, "Changed the held harmony");
         require(echo.pluck != natural.pluck && echo.pluck[0] != 0, "Inaudible hold");
         require(lift.chord.bass != previous.chord.bass && lift.chord.bass != natural.chord.bass, "Indistinct move");
         require(lift.pluck[2] != 0 && lift.pluck[5] != 0 && lift.pluck != natural.pluck, "Missing syncopation");
         if(i % 2)
         {
            move.request(UNDA22_HOLD);
         }
         static_cast<void>(move.next());
         move.request(UNDA22_MOVE);
         const auto second = move.next();
         require(second.pluck[2] == 0 && second.pluck[3] != 0 && second.chord.bass != lift.chord.bass, "Move repeated the last answer");
         stay.request(UNDA22_FLOW);
         auto continuation = flow;
         for(int j = i % 8 + 1; j < 8; ++j)
         {
            static_cast<void>(continuation.next());
         }
         const auto resumed = stay.next();
         const auto expected = i % 8 == 0 ? natural : continuation.next();
         require(resumed.pluck == expected.pluck && resumed.chord.pad == expected.chord.pad, "Release missed the next written phrase");
         previous = natural;
      }
   }
}



/*******************************************************************************
 ** Hold through an accelerated workday. Only ornaments may change.
 ** Move on must leave the held phrase once without changing tempo.
 ******************************************************************************/
void groove_control()
{
   unda::PhraseControl music(22);
   unda::Arrangement written(22);
   std::array<unda::Bar, 8> first{};
   for(auto& bar : first)
   {
      bar = music.next();
      require(bar.pluck == written.next().pluck, "Changed unheld composition");
   }
   music.request(UNDA22_HOLD);
   const auto echo = music.next();
   require(echo.chord.bass == first.back().chord.bass && echo.chord.pad == first.back().chord.pad && echo.energy == first.back().energy, "Hold lost the current chord");
   require(echo.pluck[0] > echo.pluck[3] && echo.pluck[3] > echo.pluck[6], "Missing hold echo");
   unsigned variations = 0;
   for(unsigned lap = 0; lap < 1800; ++lap)
   {
      for(const auto& original : first)
      {
         const auto held = music.next();
         require(held.chord.pad == original.chord.pad && held.chord.bass == original.chord.bass && held.energy == original.energy && held.theme == original.theme,
                 "Hold escaped the groove");
         require(std::ranges::count(held.pluck, 0) == std::ranges::count(original.pluck, 0), "Hold changed density");
         variations += held.pluck != original.pluck ? 1u : 0u;
      }
   }
   require(variations > 1800, "Frozen ornament");
   music.request(UNDA22_MOVE);
   music.request(UNDA22_MOVE);
   music.request(UNDA22_HOLD);
   const auto answer = music.next();
   require(answer.chord.bass != first.back().chord.bass && answer.chord.bass != first.front().chord.bass, "Move repeated the old bass");
   require(answer.theme != first.front().theme && std::abs(answer.energy - first.back().energy) < 0.04f, "Unrelated arrival");
   for(size_t i = 1; i < 8; ++i)
   {
      require(music.next().theme == answer.theme, "Move repeated");
   }
   auto repeated = music;
   repeated.request(UNDA22_MOVE);
   const auto displaced = repeated.next();
   repeated.request(UNDA22_HOLD);
   static_cast<void>(repeated.next());
   bool varied = false;
   for(unsigned bar = 1; bar <= 128; ++bar)
   {
      const auto held = repeated.next();
      if(bar % 8 == 0 && held.pluck != displaced.pluck)
      {
         varied = true;
      }
   }
   require(varied, "Second answer froze during hold");
   require(music.next().pluck == written.next().pluck, "Natural score did not resume");
   music.request(UNDA22_HOLD);
   music.request(UNDA22_FLOW);
   for(int i = 0; i < 16; ++i)
   {
      require(music.next().pluck == written.next().pluck, "Cancelled hold interrupted flow");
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
   reversible_focus();
   spare_replies();
   for(const auto mode : {UNDA22_MODE_DEEP_FOCUS, UNDA22_MODE_LESS_MELODY})
   {
      focus_level<1>(mode);
      focus_level<2>(mode);
   }
   listening_cues();
   mid_phrase_cues();
   listening_study();
   direction_contrast();
   groove_control();
   score_examples();
   melodic_voices(capture);
   std::puts("Music passed");
}
catch(const std::exception& failure)
{
   std::fprintf(stderr, "Fixture error: %s\n", failure.what());
   return EXIT_FAILURE;
}
