/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_SCORE_HPP
#define UNDA22_SCORE_HPP

#include "voices.hpp"

namespace unda
{
using Motif = std::array<int, 5>;
using Line = std::array<int, 16>;



/*******************************************************************************
 ** MIDI pitches, C4 = 60. The bass is independent of the upper inversion.
 ******************************************************************************/
struct Chord
{
   int bass;
   Voicing pad;
   Motif outline;
};



/*******************************************************************************
 ** E4 stays in the inner voices. The last two colors suspend E and borrow
 ** D sharp from F sharp Dorian for a fleeting B major sonority.
 ******************************************************************************/
inline constexpr std::array<Chord, 10> harmony{{{38, {50, 57, 61, 64, 66}, {57, 64, 66, 61, 64}},
                                                {37, {49, 57, 59, 64, 69}, {57, 64, 69, 59, 64}},
                                                {30, {42, 57, 61, 64, 68}, {57, 64, 68, 61, 64}},
                                                {28, {40, 56, 59, 64, 66}, {56, 64, 66, 59, 64}},
                                                {35, {47, 54, 57, 61, 64}, {57, 61, 64, 54, 61}},
                                                {33, {45, 52, 59, 61, 64}, {57, 61, 64, 59, 61}},
                                                {28, {40, 56, 59, 61, 64}, {56, 61, 64, 59, 61}},
                                                {38, {50, 54, 61, 64, 69}, {54, 61, 64, 57, 61}},
                                                {28, {40, 57, 59, 64, 66}, {57, 64, 66, 59, 64}},
                                                {35, {47, 54, 61, 64, 75}, {54, 61, 63, 59, 61}}}};

using Route = std::array<int, 4>;
inline constexpr std::array<Route, 9> routes{{{0, 1, 2, 3}, {0, 1, 2, 6}, {4, 0, 2, 3}, {4, 7, 5, 6}, {0, 5, 3, 2}, {7, 4, 2, 6}, {2, 1, 0, 8}, {4, 5, 0, 6}, {2, 9, 7, 8}}};



/*******************************************************************************
 ** A conductor selects a phrase direction. The score can regenerate a given
 ** bar from that immutable decision and a seed, including after a queue edit.
 ******************************************************************************/
struct Direction
{
   uint32_t route = 2;
   uint32_t theme = 0;
   float energy = 0.34f;
   uint32_t phrase = 0;
   bool arrival = false;
};



/*******************************************************************************
 ** One short foreground part at a time. Zero represents a rest.
 ******************************************************************************/
struct Bar
{
   Chord chord{};
   Line pluck{};
   Line lead{};
   float energy = 0;
   int theme = 0;
   Instrument instrument = Instrument::saw;



   /*******************************************************************************
    ** Share the exact octave decisions with the four-bar listening guide.
    ******************************************************************************/
   bool upper_lead(size_t step) const noexcept
   {
      return energy > 0.71f && lead[step] && lead[step] <= 76;
   }



   /*******************************************************************************
    ** The pluck yields its extra octave whenever the lead plays on that step.
    ******************************************************************************/
   bool upper_pluck(size_t step) const noexcept
   {
      return energy > 0.59f && pluck[step] && pluck[step] <= 76 && !lead[step] && (step == 0 || step == 6);
   }
};



/*******************************************************************************
 ** Reject clashes, out-of-range notes and large jumps. Favor chord tones,
 ** a recognizable rising head, small intervals and room at the cadence.
 ******************************************************************************/
inline int fit(const Motif& notes, const Chord& chord) noexcept
{
   int points = 30;
   int previous = 0;
   for(int midi : notes)
   {
      if(midi == 0)
      {
         points += 2;
         continue;
      }
      const auto interval = previous == 0 ? 0 : std::abs(midi - previous);
      if(midi < 52 || midi > 80 || (previous != 0 && interval > 10))
      {
         return -1;
      }
      bool member = false;
      for(const auto pad : chord.pad)
      {
         member |= pad % 12 == midi % 12;
      }
      constexpr std::array<int, 7> key{1, 2, 4, 6, 8, 9, 11};
      if(!member && std::find(key.begin(), key.end(), midi % 12) == key.end())
      {
         return -1;
      }
      points += member ? 3 : -2;
      points -= previous == midi ? 8 : interval / 5;
      previous = midi;
   }
   return points + (notes[0] < notes[1] && notes[1] < notes[2] ? 4 : 0);
}



/*******************************************************************************
 ** Preserve the original outline if a proposed ornament fails the musical test.
 ******************************************************************************/
inline Motif select_motif(const Chord& chord, Direction direction, uint32_t variation) noexcept
{
   const auto& n = chord.outline;
   const std::array<Motif, 4> options{{n, {n[2], n[1], n[0], n[3], n[1]}, {n[3], n[1], n[2], n[1], n[0]}, {n[1], n[3], n[0], n[1], n[2]}}};
   auto candidate = options[direction.theme % options.size()];
   if(variation % 5 == 0)
   {
      candidate[4] = 0;
   }
   else if(variation % 5 == 1)
   {
      std::swap(candidate[3], candidate[4]);
   }
   if(fit(candidate, chord) < 29)
   {
      return n;
   }
   return candidate;
}



/*******************************************************************************
 ** Compose the first twelve minutes from the score. After the handoff the
 ** conductor supplies evolving themes, routes and levels instead of a timer.
 ******************************************************************************/
class Score
{
 public:
   /*******************************************************************************
    ** The same seed regenerates the same ornament for any bar.
    ******************************************************************************/
   explicit Score(uint64_t seed) noexcept : seed_(seed)
   {
   }



   /*******************************************************************************
    ** Keep timing in sixteenths. The closest answer to a new voicing replaces
    ** the old fifth rather than retriggering the full chord with the pluck.
    ******************************************************************************/
   Bar write(uint64_t index, Direction direction) const noexcept
   {
      const auto roll = choice(seed_, index, Lane::melody);
      if(index < 360)
      {
         direction = opening(index);
      }
      Bar bar;
      bar.chord = chord_at(index, direction);
      bar.energy = direction.energy;
      bar.theme = static_cast<int>(direction.theme);
      bar.instrument = foreground(index);
      const auto notes = index < 8 ? bar.chord.outline : select_motif(bar.chord, direction, roll);
      const bool thinning = index == 59 || index == 148 || index == 149 || index == 269 || (index >= 356 && index < 360);
      if(!thinning)
      {
         if(index % 2 == 0)
         {
            const bool displaced = index >= 150 && direction.theme % 2 == 1;
            bar.pluck[0] = notes[0];
            bar.pluck[3] = notes[1];
            bar.pluck[6] = notes[2];
            bar.pluck[displaced ? 9 : 10] = notes[3];
            bar.pluck[displaced ? 13 : 12] = notes[4];
         }
         else if(index < 8 || (index % 8 != 7 && (index >= 32 || index % 4 != 3)))
         {
            const auto shift = index >= 8 && (index < 32 || roll % 4 == 0) ? 1u : 0u;
            bar.pluck[2 + shift] = notes[3];
            bar.pluck[5 + shift] = notes[2];
            bar.pluck[8 + shift] = notes[1];
         }
         answer(bar, index, direction);
         orchestrate(bar, index);
      }
      return bar;
   }

 private:
   uint64_t seed_;



   /*******************************************************************************
    ** Let one instrument carry three eight-bar phrases. After the written
    ** opening alternate between close and wide voices. Within each pair the
    ** choice is repeatable for the session, independent of render buffers.
    ******************************************************************************/
   Instrument foreground(uint64_t index) const noexcept
   {
      using enum Instrument;
      constexpr std::array opening_parts{saw, keys, glass, saw, sustain, keys, glass, sustain, saw, keys, glass, sustain, saw, glass, keys};
      const auto section = index / 24;
      if(section < opening_parts.size())
      {
         return opening_parts[section];
      }
      const bool alternate = choice(seed_, section, Lane::rhythm) % 2 != 0;
      return section % 2 ? (alternate ? sustain : glass) : (alternate ? keys : saw);
   }



   /*******************************************************************************
    ** Leave room for the slower keys, raise the answering figure on glass,
    ** and clear the pluck underneath a sustained response. Write these choices
    ** into the score, so both the guide and the visual events hear them.
    ******************************************************************************/
   static void orchestrate(Bar& bar, uint64_t index) noexcept
   {
      if(bar.instrument == Instrument::keys && index % 2 == 0)
      {
         bar.pluck[3] = 0;
         bar.pluck[9] = 0;
         bar.pluck[10] = 0;
      }
      if(bar.instrument == Instrument::glass && index % 2 == 1)
      {
         for(auto& pitch : bar.pluck)
         {
            if(pitch && pitch <= 72)
            {
               pitch += 12;
            }
         }
      }
      if(bar.instrument == Instrument::sustain)
      {
         if(bar.lead == Line{} && index % 4 == 1)
         {
            bar.lead[2] = bar.chord.outline[1] + 12;
            bar.lead[9] = bar.chord.outline[0] + 12;
         }
         if(bar.lead != Line{})
         {
            bar.pluck = {};
         }
      }
   }



   /*******************************************************************************
    ** Keep the first descent and the release stable. Vary the accompaniment
    ** in eight-bar phrases, then let the melodic arc open over several minutes.
    ******************************************************************************/
   Direction opening(uint64_t bar) const noexcept
   {
      const auto phrase = static_cast<uint32_t>(bar / 8);
      const auto pick = choice(seed_, phrase, Lane::melody);
      const auto f = static_cast<float>(bar);
      const float energy = bar < 60 ? 0.18f + f * 0.0022f
         : bar < 150                ? 0.312f + (f - 60) * 0.0023f
         : bar < 270                ? 0.519f + (f - 150) * 0.0035f
                                    : 0.939f - (f - 270) * 0.0074f;
      const auto theme = bar < 60 || bar >= 270 ? 0u : (bar < 150 ? pick % 2 : 1 + pick % 3);
      return {pick % 7, theme, energy, phrase, false};
   }



   /*******************************************************************************
    ** Select a two-bar chord. The written pickups have their own bar origin.
    ******************************************************************************/
   static Chord chord_at(uint64_t bar, Direction direction) noexcept
   {
      auto route = direction.route;
      auto origin = uint64_t{0};
      if(bar < 56)
      {
         route = bar < 32 ? 0 : 1;
      }
      else if(bar < 60)
      {
         return harmony[bar < 58 ? 4 : 6];
      }
      else if(bar < 150)
      {
         origin = 60;
         route = bar < 68 ? 0 : (bar >= 108 && bar < 116 ? 3 : route);
      }
      else if(bar < 270)
      {
         origin = 150;
         route = bar >= 238 ? 5 : route;
      }
      else if(bar < 356)
      {
         origin = 270;
         route = bar < 278 ? 0 : route;
      }
      else if(bar < 360)
      {
         return harmony[bar < 358 ? 6 : 0];
      }
      else
      {
         origin = 360;
      }
      auto chord = harmony[routes[route][((bar - origin) / 2) % 4]];
      if(bar >= 32 && bar < 56)
      {
         for(auto& pitch : chord.pad)
         {
            if(pitch == 61 && std::find(chord.pad.begin(), chord.pad.end(), 59) == chord.pad.end())
            {
               pitch = 59;
            }
         }
      }
      return chord;
   }



   /*******************************************************************************
    ** Reserve the long response for the arrival. Early answers leave most of
    ** the second bar clear. Later themes transfer a pluck figure into the lead.
    ******************************************************************************/
   static void answer(Bar& bar, uint64_t index, Direction direction) noexcept
   {
      auto& line = bar.lead;
      if(index < 60)
      {
         return;
      }
      if(index >= 270 && index <= 274)
      {
         constexpr std::array<Line, 5> statement{{{69, 0, 0, 0, 0, 0, 73, 0, 0, 0, 0, 0, 76},
                                                  {76, 0, 0, 0, 0, 0, 73},
                                                  {0, 0, 71, 0, 0, 0, 0, 0, 69},
                                                  {0, 0, 0, 0, 69},
                                                  {68, 0, 0, 0, 0, 0, 0, 0, 66}}};
         line = statement[index - 270];
         return;
      }
      if(index < 150 && index % 4 == 0)
      {
         line[0] = 69;
         line[6] = index < 108 ? 73 : 71;
         line[12] = index < 108 ? 76 : 69;
      }
      else if(index >= 150 && index < 270)
      {
         const auto phase = (index - 150) % 8;
         if(phase == 0 || phase == 4)
         {
            line[0] = phase == 0 ? 69 : 66;
            line[6] = phase == 0 ? 73 : 69;
            line[12] = phase == 0 ? 76 : 73;
         }
         else if(phase == 2 || phase == 6)
         {
            line[2] = phase == 2 ? 71 : 68;
            line[8] = phase == 2 ? 69 : 66;
         }
         else if(index >= 222 && phase == 1)
         {
            line[6] = 73;
         }
      }
      else if(index >= 278 && bar.energy > 0.39f && index % 4 == 0)
      {
         const auto& shape = bar.chord.outline;
         line[0] = shape[direction.theme % 3] + 12;
         line[6] = shape[1] + 12;
         if(direction.arrival || bar.energy > 0.65f)
         {
            line[12] = shape[direction.theme == 1 ? 0 : 2] + 12;
         }
      }
   }
};
}
#endif
