/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_ARRANGEMENT_HPP
#define UNDA22_ARRANGEMENT_HPP

#include "score.hpp"

namespace unda
{
/*******************************************************************************
 ** A rolling 64-phrase sketch defines the contour for about seventeen minutes.
 ** Each new arc chooses its own duration, crest and contrasting theme.
 ******************************************************************************/
class Arcs
{
 public:
   /*******************************************************************************
    ** Begin after the written opening with Bm11 and a different theme.
    ******************************************************************************/
   explicit Arcs(uint64_t seed) noexcept : seed_(seed)
   {
      for(auto& direction : future_)
      {
         direction = compose();
      }
   }



   /*******************************************************************************
    ** Consume the oldest decision and extend the far horizon by one phrase.
    ******************************************************************************/
   Direction take() noexcept
   {
      const auto current = future_[cursor_];
      future_[cursor_] = compose();
      cursor_ = (cursor_ + 1) % future_.size();
      return current;
   }

 private:
   uint64_t seed_;
   uint32_t number_ = 0;
   uint32_t age_ = 0;
   uint32_t duration_ = 0;
   uint32_t crest_ = 0;
   uint32_t theme_ = 0;
   uint32_t last_theme_ = 0;
   uint32_t since_return_ = 0;
   std::array<Direction, 64> future_{};
   size_t cursor_ = 0;



   /*******************************************************************************
    ** Remember the two most recent shapes. Reintroduce the opening voice
    ** after a period of absence, in the context of the current bass movement.
    ******************************************************************************/
   Direction compose() noexcept
   {
      const auto roll = choice(seed_, number_, Lane::melody);
      if(age_ == duration_)
      {
         duration_ = 21 + roll % 19;
         crest_ = duration_ * (55 + roll / 37 % 19) / 100;
         age_ = 0;
         uint32_t candidate = 1 + roll / 101 % 3;
         while(candidate == theme_ || candidate == last_theme_)
         {
            candidate = 1 + candidate % 3;
         }
         last_theme_ = theme_;
         theme_ = candidate;
      }
      const auto progress = age_ <= crest_ ? static_cast<float>(age_) / static_cast<float>(crest_)
                                           : static_cast<float>(duration_ - age_) / static_cast<float>(duration_ - crest_);
      const auto smooth = progress * progress * (3 - 2 * progress);
      const auto recall = since_return_ >= 17 && age_ + 1 == crest_;
      const auto echo = since_return_ <= 2 && number_ > 2;
      const auto theme = recall || echo ? 0 : theme_;
      since_return_ = recall ? 0 : since_return_ + 1;
      const auto energy = 0.27f + 0.61f * smooth;
      const auto arrival = age_ == crest_;
      ++age_;
      return {2, theme, energy, number_++, arrival};
   }
};



/*******************************************************************************
 ** Detailed notes cover eight to sixteen bars. Harmonic decisions cover the
 ** next eight phrases. Only the unplayed end is extended at a phrase boundary.
 ******************************************************************************/
class Arrangement
{
 public:
   /*******************************************************************************
    ** Prepare the first two phrases before starting audio.
    ******************************************************************************/
   explicit Arrangement(uint64_t seed) noexcept : seed_(seed), score_(seed), arcs_(seed)
   {
      for(auto& plan : harmony_)
      {
         plan = harmonize();
      }
      extend();
      extend();
   }



   /*******************************************************************************
    ** An exhausted queue keeps the last groove, clock and effect tails alive.
    ** Resume at the next intact phrase without skipping a written bar.
    ******************************************************************************/
   Bar next(bool ready = true) noexcept
   {
      if(ready && spare_ == 0 && queued_ <= 8)
      {
         extend();
      }
      if(queued_ == 0)
      {
         spare_ = (spare_ + 1) % 8;
         auto sustain = current_;
         sustain.lead = {};
         sustain.pluck = {};
         return sustain;
      }
      current_ = queue_[read_];
      read_ = (read_ + 1) % queue_.size();
      --queued_;
      return current_;
   }



   /*******************************************************************************
    ** Phrase control consumes eight bars at a time. At those boundaries
    ** another full phrase is already in the ring, even across a wrap.
    ******************************************************************************/
   const Bar& upcoming(size_t offset) const noexcept
   {
      return queue_[(read_ + offset) % queue_.size()];
   }



   /*******************************************************************************
    ** Phrase control always reads intact phrases with a queued bar in reserve.
    ******************************************************************************/
   int next_bass() const noexcept
   {
      return upcoming(0).chord.bass;
   }



   /*******************************************************************************
    ** Revoice the next uncommitted phrase after the written opening. Keep its
    ** bass route and tension so no queued music or sounding note changes.
    ******************************************************************************/
   void revise() noexcept
   {
      auto& next = harmony_[next_phrase_];
      next.theme = (next.theme + 1) % 4;
   }

 private:
   uint64_t seed_;
   Score score_;
   Arcs arcs_;
   std::array<Direction, 8> harmony_{};
   size_t next_phrase_ = 0;
   uint32_t last_route_ = 2;
   uint32_t previous_theme_ = 0;
   std::array<Bar, 16> queue_{};
   Bar current_{};
   uint64_t bar_ = 0;
   size_t queued_ = 0;
   size_t read_ = 0;
   size_t spare_ = 0;



   /*******************************************************************************
    ** Leave the bass route alone when the main figure changes. A new harmony
    ** can answer a settled theme after at least two phrases.
    ******************************************************************************/
   Direction harmonize() noexcept
   {
      auto direction = arcs_.take();
      if(direction.phrase % 2 == 0 && previous_theme_ == direction.theme && !direction.arrival)
      {
         const auto pick = choice(seed_, direction.phrase, Lane::rhythm);
         last_route_ = (last_route_ + 1 + pick % 8) % 9;
      }
      direction.route = last_route_;
      previous_theme_ = direction.theme;
      return direction;
   }



   /*******************************************************************************
    ** The first 360 bars have written harmony. Later phrases consume only
    ** the oldest harmonic plan, keeping the rest available for future changes.
    ******************************************************************************/
   void extend() noexcept
   {
      Direction direction;
      if(bar_ >= 360)
      {
         direction = harmony_[next_phrase_];
         harmony_[next_phrase_] = harmonize();
         next_phrase_ = (next_phrase_ + 1) % harmony_.size();
      }
      for(int i = 0; i < 8; ++i)
      {
         queue_[(read_ + queued_) % queue_.size()] = score_.write(bar_++, direction);
         ++queued_;
      }
   }
};
}
#endif
