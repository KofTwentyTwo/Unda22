/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_MASTER_HPP
#define UNDA22_MASTER_HPP

#include "voices.hpp"

namespace unda
{
/*******************************************************************************
 ** Fixed delay storage. The caller chooses the tap length once at construction.
 ******************************************************************************/
template <size_t Capacity, int Scale>
struct Delay
{
   std::array<float, Capacity * Scale> buffer{};
   size_t cursor = 0;
   size_t length = Capacity * Scale;
   float last = 0;



   /*******************************************************************************
    ** Return a damped tap and feed the next trip through the delay.
    ******************************************************************************/
   template <int Percent>
   float tap(float value) noexcept
   {
      last += response<Scale>(Percent / 100.0f) * (buffer[cursor] - last);
      buffer[cursor] = value;
      if(++cursor == length)
      {
         cursor = 0;
      }
      return last;
   }



   /*******************************************************************************
    ** All-pass diffusion breaks up discrete reflections without a resonant peak.
    ******************************************************************************/
   float diffuse(float value) noexcept
   {
      const float out = buffer[cursor] - 0.61f * value;
      tap<100>(value + 0.61f * out);
      return out;
   }
};



/*******************************************************************************
 ** An eight-line feedback delay network. The reflection matrix subtracts
 ** each tap from twice the mean, so only damping sets the decay time.
 ******************************************************************************/
template <int Scale = 1>
class Room
{
 public:
   /*******************************************************************************
    ** Stagger reflections in each ear. The feedback paths span 35 to 82 ms.
    ******************************************************************************/
   Room() noexcept
   {
      constexpr std::array<size_t, 8> lengths{1697, 2033, 2311, 2657, 2939, 3299, 3593, 3917};
      for(size_t i = 0; i < lines_.size(); ++i)
      {
         lines_[i].length = lengths[i] * Scale;
      }
   }



   /*******************************************************************************
    ** Feed the same room through each chord and direction change.
    ******************************************************************************/
   Stereo next(Stereo send) noexcept
   {
      const auto left = a_.diffuse(b_.diffuse(send.left));
      const auto right = c_.diffuse(d_.diffuse(send.right));
      const auto common = (previous_.left + previous_.right) * 0.25f;
      Stereo sum;
      for(size_t i = 0; i < lines_.size(); i += 2)
      {
         sum.left += lines_[i].template tap<46>(left + 0.835f * (common - lines_[i].last));
         sum.right += lines_[i + 1].template tap<46>(right + 0.835f * (common - lines_[i + 1].last));
      }
      previous_ = sum;
      return sum;
   }

 private:
   Delay<263, Scale> a_;
   Delay<401, Scale> b_;
   Delay<337, Scale> c_;
   Delay<569, Scale> d_;
   std::array<Delay<3920, Scale>, 8> lines_{};
   Stereo previous_;
};



/*******************************************************************************
 ** One low shelf, one upper shelf and a DC blocker per channel. Sum the
 ** sidechain-controlled returns before applying the tonal balance.
 ******************************************************************************/
template <int Scale = 1>
struct Channel
{
   float low = 0;
   float high = 0;
   float dc = 0;
   float previous = 0;
   float midpoint = 0;



   /*******************************************************************************
    ** Keep low midrange definition as the pad widens.
    ******************************************************************************/
   float equalize(float value) noexcept
   {
      low += response<Scale>(0.125f) * (value - low);
      high += response<Scale>(0.54f) * (value - high);
      value += 1.28f * (high - low);
      dc += response<Scale>(0.0017f) * (value - dc);
      return value - dc;
   }



   /*******************************************************************************
    ** A soft ceiling with unit small-signal gain and a 0.79 asymptote.
    ******************************************************************************/
   static float ceiling(float value) noexcept
   {
      const auto relative = value / 0.79f;
      const auto square = relative * relative;
      return value / std::sqrt(std::sqrt(1 + square * square));
   }



   /*******************************************************************************
    ** Interpolate before the nonlinearity and filter before decimation.
    ** The stereo detector provides additional headroom outside the soft knee.
    ******************************************************************************/
   float finish(float input) noexcept
   {
      const auto next = ceiling(0.5f * (previous + input));
      const auto out = 0.25f * (midpoint + 2 * ceiling(previous) + next);
      midpoint = next;
      previous = input;
      return out;
   }
};



/*******************************************************************************
 ** Keep creative mix controls separate from endpoint and personal volume.
 ******************************************************************************/
template <int Scale = 1>
class Master
{
 public:
   /*******************************************************************************
    ** A dotted eighth and a five-sixteenth echo cross the stereo field.
    ** Only pluck and lead enter the echo. Pads duck more deeply than their tails.
    ******************************************************************************/
   Stereo process(const Groove& groove, const VoicesMix& voices, const Tone& tone = {}) noexcept
   {
      const auto& melody = voices.melody;
      const auto& pad = voices.pad;
      const auto& drums = groove.drums;
      const auto old_left = left_echo_.last;
      const auto left = left_echo_.template tap<32>(melody.right + right_echo_.last * 0.32f);
      const auto right = right_echo_.template tap<30>(melody.left + old_left * 0.37f);
      const auto hall = room_.next({0.32f * pad.left + 0.64f * melody.left + 0.31f * left + 0.12f * drums.left,
                                    0.32f * pad.right + 0.64f * melody.right + 0.31f * right + 0.12f * drums.right});
      const auto pump = 0.81f * (0.41f + 0.59f * groove.duck) - 0.16f * tone.energy * (1 - groove.duck);
      const auto echo = 0.265f + 0.13f * tone.depth + 0.06f * tone.motion;
      const auto room = 0.113f + 0.07f * tone.depth - 0.025f * tone.motion;
      const auto wet = 0.65f + 0.35f * groove.duck;
      // A cubic on the low-frequency layers only, upstream of the safety stage.
      const auto bass = groove.bass;
      const auto center = groove.kick + bass - 1.8f * tone.warmth * bass * bass * bass;
      const auto l = a_.equalize(center + drums.left + pad.left * pump + wet * (melody.left + echo * left + room * hall.left));
      const auto r = b_.equalize(center + drums.right + pad.right * pump + wet * (melody.right + echo * right + room * hall.right));
      peak_ = std::max({peak_ * (Scale == 1 ? 0.99984f : 0.99992f), std::abs(l), std::abs(r)});
      fade_ = std::min(1.0f, fade_ + 1.0f / (23040 * Scale));
      const auto gain = 0.97f * fade_ / (1 + 0.64f * std::max(0.0f, peak_ - 0.62f));
      return {a_.finish(l * gain), b_.finish(r * gain)};
   }

 private:
   Delay<18000, Scale> left_echo_;
   Delay<30000, Scale> right_echo_;
   Room<Scale> room_;
   Channel<Scale> a_;
   Channel<Scale> b_;
   float peak_ = 0;
   float fade_ = 0;
};
}
#endif
