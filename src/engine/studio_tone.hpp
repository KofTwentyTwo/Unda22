/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_STUDIO_TONE_HPP
#define UNDA22_STUDIO_TONE_HPP

#include <algorithm>
#include <cmath>

namespace unda
{
struct StudioTone
{
   int energy = 50;
   int melody = 50;
   int warmth = 50;
   int depth = 50;
   int complexity = 50;
   int evolution = 50;
   int emotion = 50;
   int familiarity = 50;

   constexpr bool valid() const noexcept
   {
      for(int value : {energy, melody, warmth, depth, complexity, evolution, emotion, familiarity})
      {
         if(value < 0 || value > 100)
         {
            return false;
         }
      }
      return true;
   }

   bool operator==(const StudioTone&) const = default;
};



/*******************************************************************************
 ** Palette revision 1. Signed distances from Flow, shared by every voice.
 ******************************************************************************/
struct Tone
{
   float energy = 0;
   float melody = 0;
   float warmth = 0;
   float depth = 0;
   float complexity = 0;
   float evolution = 0;
   float emotion = 0;
   float familiarity = 0;
   float motion = 0;
};



/*******************************************************************************
 ** A 100 ms linear ramp always reaches exact bypass, even after retargeting.
 ** The triangle follows the transport, one cycle every eight bars at 120 BPM.
 ******************************************************************************/
template <int Scale>
class Automation
{
 public:
   bool set(StudioTone next) noexcept
   {
      if(!next.valid())
      {
         return false;
      }
      if(next != target_)
      {
         from_ = current_;
         target_ = next;
         remaining_ = duration;
      }
      return true;
   }

   const StudioTone& target() const noexcept
   {
      return target_;
   }

   bool active() const noexcept
   {
      return remaining_ != 0 || target_ != StudioTone{};
   }

   const Tone& next() noexcept
   {
      if(remaining_)
      {
         --remaining_;
         const auto ramp = [this](float start, int end)
         {
            const float goal = static_cast<float>(end - 50) / 50;
            return goal + (start - goal) * (static_cast<float>(remaining_) / duration);
         };
         current_ = {ramp(from_.energy, target_.energy), ramp(from_.melody, target_.melody),
                     ramp(from_.warmth, target_.warmth), ramp(from_.depth, target_.depth),
                     ramp(from_.complexity, target_.complexity), ramp(from_.evolution, target_.evolution),
                     ramp(from_.emotion, target_.emotion), ramp(from_.familiarity, target_.familiarity)};
      }
      constexpr int cycle_frames = 160 * duration;
      position_ = (position_ + 1) % cycle_frames;
      current_.motion = current_.evolution * (1 - 4 * std::abs(static_cast<float>(position_) / cycle_frames - 0.5f));
      return current_;
   }

 private:
   static constexpr int duration = 4800 * Scale;
   int remaining_ = 0;
   int position_ = 0;
   StudioTone target_;
   Tone current_;
   Tone from_;
};
}
#endif
