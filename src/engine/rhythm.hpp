/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_RHYTHM_HPP
#define UNDA22_RHYTHM_HPP

#include "studio_tone.hpp"
#include "transport.hpp"

#include <cmath>
#include <numbers>

namespace unda
{
/*******************************************************************************
 ** Match a 48 kHz one-pole time constant at twice the update rate.
 ** Two consecutive half steps retain exactly the original fraction.
 ******************************************************************************/
template <int Scale, typename Value>
inline Value response(Value amount) noexcept
{
   static_assert(Scale == 1 || Scale == 2);
   if constexpr(Scale == 2)
   {
      return amount / (1 + std::sqrt(1 - amount));
   }
   else
   {
      return amount;
   }
}



/*******************************************************************************
 ** Additional sixteenths enter in two steps. The DJ follows the same rule.
 ******************************************************************************/
inline uint32_t subdivisions(float energy) noexcept
{
   return energy > 0.67f ? 2u : energy > 0.34f ? 1u
                                               : 0u;
}



constexpr double tau = 2.0 * std::numbers::pi;



/*******************************************************************************
 ** Stereo amplitudes stay in float through the mix.
 ******************************************************************************/
struct Stereo
{
   float left = 0;
   float right = 0;
};



/*******************************************************************************
 ** Pitch increments in cycles per sample at concert A.
 ******************************************************************************/
template <int Scale>
inline double increment(int midi) noexcept
{
   return 440.0 * std::exp2((midi - 69) / 12.0) / (UNDA22_SAMPLE_RATE * Scale);
}



/*******************************************************************************
 ** Keep the two bass oscillators continuous even when the bass root changes.
 ******************************************************************************/
inline double cycle(double phase) noexcept
{
   return phase - std::floor(phase);
}



/*******************************************************************************
 ** Keep the kick and bass centered. Return the exact pump to the other buses.
 ******************************************************************************/
struct Groove
{
   float kick;
   float bass;
   Stereo drums;
   float duck;
};



/*******************************************************************************
 ** Precompute the immutable percussion transients. The 50 Hz tail releases
 ** before the next kick and the duck closes just ahead of that downbeat.
 ******************************************************************************/
template <int Scale>
struct Kit
{
   static constexpr uint32_t beat_frames = UNDA22_SAMPLE_RATE * Scale / 2;
   std::array<float, beat_frames> kick{};
   std::array<float, beat_frames> deep{};
   std::array<float, beat_frames> tight{};
   std::array<float, beat_frames> duck{};
   std::array<float, beat_frames> articulation{};
   std::array<float, 21000ULL * Scale> clap{};
   std::array<float, 18000ULL * Scale> open_hat{};
   std::array<float, 7200ULL * Scale> tick{};



   /*******************************************************************************
    ** Synthesize an original pitch envelope, filtered noise and inharmonic metal.
    ** The time constants are in seconds and do not depend on block size.
    ******************************************************************************/
   Kit() noexcept
   {
      double high = 0;
      double mid = 0;
      double low = 0;
      for(size_t i = 0; i < beat_frames; ++i)
      {
         const double t = static_cast<double>(i) / (UNDA22_SAMPLE_RATE * Scale);
         const double noise = choice(80731, i, Lane::rhythm) / 2147483648.0 - 1;
         high += response<Scale>(0.64) * (noise - high);
         mid += response<Scale>(0.13) * (noise - mid);
         low += response<Scale>(0.026) * (mid - low);
         const auto ramp = std::min(1.0, t * 3500);
         const double phase = tau * (50 * t + 2.40 * (1 - std::exp(-27 * t)) + 1.37 * (1 - std::exp(-350 * t)));
         const auto body = std::sin(phase) + 0.08 * std::sin(2 * phase) * std::exp(-17 * t);
         const auto snap = 0.285 * (high - mid) * std::exp(-210 * t);
         kick[i] = static_cast<float>(0.435 * ramp * (std::tanh(1.4 * body) * std::exp(-5.3 * t) * std::clamp(1.8 - 4.5 * t, 0.0, 1.0) + snap));
         const auto tuned = [&](double hz)
         {
            const double tuned_phase = phase + tau * (hz - 50) * t;
            return static_cast<float>(0.435 * ramp * (std::tanh(1.4 * std::sin(tuned_phase)) * std::exp(-5.3 * t) * std::clamp(1.8 - 4.5 * t, 0.0, 1.0) + snap));
         };
         deep[i] = tuned(46);
         tight[i] = tuned(55);
         const auto anticipation = std::max(0.0, (t - 0.484) / 0.016);
         duck[i] = static_cast<float>(1 - 0.83 * std::max(std::exp(-8.9 * t), anticipation * anticipation));
         articulation[i] = static_cast<float>(std::min(1.0, t * 28) * std::clamp((0.497 - t) * 55, 0.0, 1.0));
         if(i < clap.size())
         {
            const auto bursts = t < 0.0315 ? 1.8 * std::exp(-380 * std::fmod(t, 0.0105)) : 0;
            const auto env = 0.54 * std::exp(-11 * t) + bursts + 1.4 * std::exp(-58 * std::abs(t - 0.032));
            const auto shell = 0.10 * std::sin(tau * 183 * t) * std::exp(-24 * t);
            clap[i] = static_cast<float>(0.112 * ramp * std::min(1.0, static_cast<double>(clap.size() - i) / (550.0 * Scale)) * ((mid - low + 0.32 * (high - mid)) * env + shell));
         }
         if(i < open_hat.size())
         {
            const auto metal = std::sin(tau * 7901 * t) * std::sin(tau * 5234 * t)
               + std::sin(tau * 6245 * t) * std::sin(tau * 8703 * t);
            const auto edge = ((Scale == 1 ? 1.0 : 0.48) * (noise - high) + 0.073 * metal) * ramp;
            open_hat[i] = static_cast<float>(edge * (std::exp(-16 * t) + 0.65 * std::exp(-168 * t)) * std::min(1.0, static_cast<double>(open_hat.size() - i) / (550.0 * Scale)));
            if(i < tick.size())
            {
               tick[i] = static_cast<float>(edge * (std::exp(-45 * t) + 0.65 * std::exp(-168 * t)) * std::min(1.0, static_cast<double>(tick.size() - i) / (400.0 * Scale)));
            }
         }
      }
   }
};

template <int Scale>
inline const Kit<Scale> percussion_kit{};



/*******************************************************************************
 ** Each drum has its own play head. Negative positions delay rather than
 ** advance the attack. The longest tail is shorter than its retrigger interval.
 ******************************************************************************/
struct Hit
{
   int position = 0;
   float gain = 0;
   float pan = 0;



   /*******************************************************************************
    ** Consume at most one sample. Stop advancing when the tail has ended.
    ******************************************************************************/
   template <size_t Count>
   void add(const std::array<float, Count>& samples, Stereo& out) noexcept
   {
      if(position < static_cast<int>(Count))
      {
         if(position >= 0)
         {
            const auto value = samples[static_cast<size_t>(position)] * gain;
            out.left += value * (1 - pan);
            out.right += value * (1 + pan);
         }
         ++position;
      }
   }
};



/*******************************************************************************
 ** A single bass pair and kick serve every chord and section, including fills.
 ******************************************************************************/
template <int Scale = 1>
class Rhythm
{
 public:
   /*******************************************************************************
    ** Keep the downbeat fixed. Only the quieter subdivisions lean back.
    ******************************************************************************/
   void start(int root, const Pulse& pulse, float energy, const StudioTone& patch = {}) noexcept
   {
      const auto part = pulse.step() % 4;
      const bool backbeat = pulse.beat() % 2 != 0;
      const auto shade = static_cast<float>(pulse.rhythm % 101) * 0.001f;
      const auto lean = static_cast<int>(pulse.rhythm % 61);
      if(part == 0)
      {
         frame_ = 0;
         tuning_ = static_cast<float>(patch.energy - 50) / 50;
         target_ = increment<Scale>(root);
         energy_ = energy;
         if(backbeat)
         {
            clap_ = {(-350 - lean) * Scale, 0.63f + 0.51f * energy, 0};
         }
      }
      else if(part == 2)
      {
         hat_ = {(-64 - lean) * Scale, (0.095f + 0.075f * energy) * ((backbeat ? 0.86f : 0.95f) + shade), 0};
      }
      else if((part == 3 && (subdivisions(energy) >= 1 || pulse.step() == 15)) || (part == 1 && subdivisions(energy) == 2))
      {
         tick_ = {(-370 - lean) * Scale, (part == 3 ? 0.05f : 0.036f) * (0.94f + shade), backbeat ? -0.32f : 0.32f};
      }
   }



   /*******************************************************************************
    ** Glide over the first few milliseconds, away from the audible bass crest.
    ** The upper oscillator is detuned. All sub energy shares one phase.
    ******************************************************************************/
   Groove next(const Tone& tone = {}) noexcept
   {
      const auto& kit = percussion_kit<Scale>;
      const auto i = frame_;
      frame_ = (frame_ + 1) % Kit<Scale>::beat_frames;
      pitch_ += response<Scale>(0.003) * (target_ - pitch_);
      phase_ = cycle(phase_ + pitch_);
      upper_ = cycle(upper_ + pitch_ * 1.0027);
      const double a = tau * phase_;
      const double b = tau * upper_;
      const auto sub = 0.158 * std::sin(a) + 0.048 * std::sin(2 * a);
      const auto mid = 0.052 * std::sin(2 * b) + 0.038 * std::sin(3 * a)
         + 0.024 * std::sin(4 * a) + 0.013 * std::sin(6 * b);
      const auto t = static_cast<double>(i % (12000 * Scale)) / (UNDA22_SAMPLE_RATE * Scale);
      const auto gate = 0.5 + 0.5 * std::exp(-7.2 * t);
      auto bass = sub * (0.77 + 0.23 * gate) + mid * gate * (0.58 + 0.71 * energy_);
      Stereo percussion;
      clap_.add(kit.clap, percussion);
      hat_.add(kit.open_hat, percussion);
      tick_.add(kit.tick, percussion);
      auto kick = kit.kick[i];
      if(tuning_ != 0 || tone.energy != 0)
      {
         const auto other = tuning_ < 0 ? kit.deep[i] : kit.tight[i];
         kick += std::abs(tuning_) * (other - kick);
         bass += 0.42 * tone.energy * mid * gate;
      }
      // A softer shell or a brighter metallic edge, with the original timing.
      shell_.left += response<Scale>(0.24f) * (percussion.left - shell_.left);
      shell_.right += response<Scale>(0.24f) * (percussion.right - shell_.right);
      if(std::abs(shell_.left) + std::abs(shell_.right) < 1e-15f)
      {
         shell_ = {};
      }
      percussion.left += 0.55f * tone.complexity * (percussion.left - shell_.left);
      percussion.right += 0.55f * tone.complexity * (percussion.right - shell_.right);
      return {kick, static_cast<float>(bass * kit.articulation[i] * kit.duck[i]), percussion, kit.duck[i]};
   }

 private:
   double phase_ = 0;
   double upper_ = 0;
   double pitch_ = increment<Scale>(38);
   double target_ = pitch_;
   uint32_t frame_ = 0;
   float energy_ = 0;
   float tuning_ = 0;
   Stereo shell_;
   Hit clap_;
   Hit hat_;
   Hit tick_;
};
}
#endif
