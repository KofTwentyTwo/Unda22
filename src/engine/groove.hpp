/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_GROOVE_HPP
#define UNDA22_GROOVE_HPP

#include "arrangement.hpp"

#include <unda22/engine.h>

namespace unda
{
/*******************************************************************************
 ** Cache the current eight bars. Holds and answers borrow the next phrase
 ** slot without discarding any of the underlying score or resetting voices.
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
      if(pending_ != UNDA22_MOVE)
      {
         pending_ = action;
      }
   }



   /*******************************************************************************
    ** Change direction only on the first beat of a complete phrase.
    ******************************************************************************/
   Bar next() noexcept
   {
      const auto index = bar_ % phrase_.size();
      if(bar_ && index == 0)
      {
         transition();
      }
      const auto current = bar_++;
      if(held_)
      {
         return ornament(phrase_[index], current);
      }
      phrase_[index] = answering_ ? answer_.write(360 + current, direction_) : written_.next();
      return phrase_[index];
   }

 private:
   uint64_t seed_;
   Arrangement written_;
   Score answer_;
   Direction direction_;
   std::array<Bar, 8> phrase_{};
   uint64_t bar_ = 0;
   uint32_t pending_ = UNDA22_CONTINUE;
   bool held_ = false;
   bool answering_ = false;



   /*******************************************************************************
    ** Use a related progression and a contrasting theme at the outgoing
    ** energy. One answer lasts exactly eight bars, then written flow resumes.
    ******************************************************************************/
   void transition() noexcept
   {
      answering_ = pending_ == UNDA22_MOVE;
      if(pending_ != UNDA22_CONTINUE)
      {
         held_ = pending_ == UNDA22_HOLD;
         pending_ = UNDA22_CONTINUE;
      }
      if(answering_)
      {
         const auto& last = phrase_.back();
         const auto roll = choice(seed_, bar_, Lane::melody);
         direction_.theme = (static_cast<uint32_t>(last.theme) + 1 + roll % 3) % 4;
         direction_.energy = last.energy;
         direction_.route = (roll / 3) % 9;
         direction_.phrase = static_cast<uint32_t>(bar_ / 8);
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
      else if(roll % 2 && bar.pluck[2] && bar.pluck[5])
      {
         std::swap(bar.pluck[2], bar.pluck[5]);
      }
      return bar;
   }
};
}
#endif
