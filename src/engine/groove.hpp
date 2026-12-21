/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_GROOVE_HPP
#define UNDA22_GROOVE_HPP

#include "arrangement.hpp"

#include <unda22/engine.h>

#include <algorithm>
#include <span>
#include <utility>

namespace unda
{
/*******************************************************************************
 ** Keep phrase decisions on the render thread. Only note choices change.
 ** The sample clock, sounding voices and effects keep running.
 ******************************************************************************/
class PhraseControl
{
 public:
   /*******************************************************************************
    ** Preserve the default arrangement until a listener requests a change.
    ******************************************************************************/
   explicit PhraseControl(uint64_t seed) noexcept : seed_(seed), written_(seed), answer_(seed)
   {
   }



   /*******************************************************************************
    ** Move wins over a hold or a release for the same transition.
    ******************************************************************************/
   void request(uint32_t action) noexcept
   {
      if(action >= UNDA22_MODE_FLOW)
      {
         requested_mode_ = action;
      }
      else if(pending_ != UNDA22_MOVE)
      {
         pending_ = action;
      }
   }



   /*******************************************************************************
    ** Cache one complete phrase. A hold echoes the last bar, then circles the
    ** phrase. A move or a release starts a fresh phrase on this downbeat.
    ******************************************************************************/
   Bar next() noexcept
   {
      const auto action = bar_ ? std::exchange(pending_, UNDA22_CONTINUE) : UNDA22_CONTINUE;
      const bool holding = action == UNDA22_HOLD || (held_ && action == UNDA22_CONTINUE);
      const bool changed = bar_ && !holding && mode_ != requested_mode_;
      if(changed)
      {
         mode_ = requested_mode_;
      }
      const auto current = bar_++;
      if(action == UNDA22_HOLD && !held_)
      {
         held_ = true;
         cue_ = 0;
         return arrange(echo(previous()));
      }
      if(action == UNDA22_MOVE)
      {
         answer(current);
         held_ = false;
         cursor_ = 0;
      }
      if(action == UNDA22_FLOW && held_)
      {
         held_ = false;
         cursor_ = phrase_.size();
      }
      if(cursor_ == phrase_.size())
      {
         if(!held_)
         {
            for(auto& bar : phrase_)
            {
               bar = written_.next();
            }
         }
         cursor_ = 0;
      }
      const auto offset = cursor_ % 4;
      if(offset == 0 || (changed && cue_))
      {
         const auto here = describe(cursor_ - offset, current - offset, std::span{played_}.first(offset));
         const auto next = describe(cursor_ - offset + 4, current - offset + 4);
         cue_ = here | (static_cast<uint64_t>(next) << 32);
      }
      const auto& bar = phrase_[cursor_++];
      played_[offset] = arrange(held_ ? ornament(bar, current) : bar);
      return played_[offset];
   }



   /*******************************************************************************
    ** The pair changes only at a four-bar boundary or a listener intervention.
    ******************************************************************************/
   uint64_t cue() const noexcept
   {
      return cue_;
   }

 private:
   uint64_t cue_ = 0;
   uint64_t seed_;
   Arrangement written_;
   Score answer_;
   std::array<Bar, 8> phrase_{};
   std::array<Bar, 4> played_{};
   size_t cursor_ = phrase_.size();
   uint64_t bar_ = 0;
   uint32_t pending_ = UNDA22_CONTINUE;
   bool held_ = false;
   uint32_t requested_mode_ = UNDA22_MODE_FLOW;
   uint32_t mode_ = UNDA22_MODE_FLOW;



   /*******************************************************************************
    ** Edit a copy so a cached phrase can return to Flow. Deep Focus keeps
    ** both ends of the written line, including the G sharp to F sharp resolution.
    ******************************************************************************/
   Bar arrange(Bar bar) const noexcept
   {
      if(mode_ == UNDA22_MODE_LESS_MELODY)
      {
         // Leave sounding voices alone. Keep only the downbeat of each new call.
         const auto first = bar.lead[0];
         bar.lead = {first};
         bar.focused = true;
      }
      else if(mode_ == UNDA22_MODE_DEEP_FOCUS)
      {
         bar.focused = true;
         if(bar.lead[0] && bar.lead[12])
         {
            std::fill(bar.lead.begin() + 1, bar.lead.begin() + 12, 0);
         }
      }
      return bar;
   }



   /*******************************************************************************
    ** Read across the phrase seam without consuming another bar. While held,
    ** apply the same ornament decisions to copies using their future bar numbers.
    ** The foreground is the lead if present, otherwise the plucked figure.
    ** Preserve the first three actual pitches and their register direction.
    ******************************************************************************/
   uint32_t describe(size_t offset, uint64_t start, std::span<const Bar> played = {}) const noexcept
   {
      std::array<Bar, 4> bars;
      // A new mode can change the forecast, never the notes already heard.
      std::copy(played.begin(), played.end(), bars.begin());
      for(size_t i = played.size(); i < bars.size(); ++i)
      {
         if(held_)
         {
            bars[i] = ornament(phrase_[(offset + i) % phrase_.size()], start + i);
         }
         else
         {
            bars[i] = offset < phrase_.size() ? phrase_[offset + i] : written_.upcoming(i);
         }
         bars[i] = arrange(bars[i]);
      }
      const auto pitch = [](int midi)
      { return static_cast<uint32_t>(midi % 12 + 1); };
      uint32_t word = pitch(bars[0].chord.bass) | (pitch(bars[2].chord.bass) << 4);
      constexpr Line rest{};
      int replies = 0;
      for(const auto& bar : bars)
      {
         const bool lead = bar.lead != rest;
         replies += lead;
         for(size_t step = 0; step < bar.lead.size(); ++step)
         {
            word |= static_cast<uint32_t>(bar.upper_lead(step)) << 25;
            word |= static_cast<uint32_t>(bar.upper_pluck(step)) << 26;
         }
      }
      word |= static_cast<uint32_t>(replies > 0) << 22;
      word |= static_cast<uint32_t>(replies > 1) << 23;
      word |= static_cast<uint32_t>(bars.back().pluck == rest && bars.back().lead == rest) << 24;
      word |= subdivisions(bars.front().energy) << 27;
      word |= static_cast<uint32_t>(bars.front().energy * 8) << 29;
      int first = 0;
      int last = 0;
      int count = 0;
      for(size_t i = 0; i < bars.size() && count < 3; ++i)
      {
         for(const int note : replies ? bars[i].lead : bars[i].pluck)
         {
            if(note)
            {
               first = count ? first : note;
               last = note;
               word |= pitch(note) << (8 + 4 * count);
               if(++count == 3)
               {
                  break;
               }
            }
         }
      }
      word |= static_cast<uint32_t>(last > first) << 20;
      word |= static_cast<uint32_t>(last < first) << 21;
      return word;
   }



   /*******************************************************************************
    ** The cursor advances only after returning a bar. A hold echoes that bar.
    ******************************************************************************/
   const Bar& previous() const noexcept
   {
      return phrase_[cursor_ - 1];
   }



   /*******************************************************************************
    ** Answer the last chord with a descending octave echo. Keep the original
    ** bass, pad, drums and energy even if the last bar was a melodic rest.
    ******************************************************************************/
   static Bar echo(Bar bar) noexcept
   {
      const auto& shape = bar.chord.outline;
      bar.lead = {};
      bar.pluck = {};
      bar.pluck[0] = shape[1] + 12;
      bar.pluck[3] = shape[0] + 12;
      bar.pluck[6] = shape[1];
      bar.pluck[12] = shape[3];
      return bar;
   }



   /*******************************************************************************
    ** Start on a different bass root from both the outgoing chord and its
    ** expected continuation. Give the new progression a syncopated upper
    ** figure with a shorter response, leaving the last bar clear to resolve.
    ******************************************************************************/
   void answer(uint64_t current) noexcept
   {
      const auto& last = previous();
      const auto next = cursor_ == phrase_.size() && !held_ ? written_.next_bass() : phrase_[cursor_ % 8].chord.bass;
      const auto roll = choice(seed_, current, Lane::melody);
      Direction direction;
      direction.theme = (static_cast<uint32_t>(last.theme) + 1 + roll % 3) % 4;
      direction.energy = last.energy;
      direction.route = (roll / 3) % routes.size();
      for(size_t i = 0; i < routes.size(); ++i)
      {
         const auto root = harmony[routes[direction.route][0]].bass;
         if(root != last.chord.bass && root != next)
         {
            break;
         }
         direction.route = (direction.route + 1) % routes.size();
      }
      // Alternate the accents when leaving another answer, including a held one.
      const bool displaced = phrase_.front().pluck[2] != 0;
      for(size_t i = 0; i < phrase_.size(); ++i)
      {
         auto& bar = phrase_[i];
         bar = answer_.write(360 + current / 8 * 8 + i, direction);
         const auto& shape = bar.chord.outline;
         bar.pluck = {};
         if(i % 2 == 0)
         {
            bar.pluck[0] = shape[0] + 12;
            bar.pluck[displaced ? 3 : 2] = shape[1] + 12;
            bar.pluck[5] = shape[2];
            bar.pluck[displaced ? 7 : 8] = shape[direction.theme % 2] + 12;
            bar.pluck[displaced ? 10 : 11] = shape[1];
            bar.pluck[14] = shape[3];
         }
         else if(i < 7)
         {
            bar.pluck[2] = shape[2];
            bar.pluck[6] = shape[1];
            bar.pluck[displaced ? 11 : 9] = shape[0];
         }
      }
   }



   /*******************************************************************************
    ** Trade only two inner replies. Keep their pitches, number, onset grid,
    ** lead, voicing and bass intact. The nonmusical clock never drives variation.
    ******************************************************************************/
   Bar ornament(Bar bar, uint64_t current) const noexcept
   {
      const auto roll = choice(seed_, current, Lane::melody);
      if(roll % 3 && bar.pluck[3] && bar.pluck[6])
      {
         std::swap(bar.pluck[3], bar.pluck[6]);
      }
      else if(roll % 3 && bar.pluck[3] && bar.pluck[5])
      {
         std::swap(bar.pluck[3], bar.pluck[5]);
      }
      else if(roll % 2 && bar.pluck[2] && bar.pluck[5])
      {
         std::swap(bar.pluck[2], bar.pluck[5]);
      }
      return bar;
   }
};
}
#endif
