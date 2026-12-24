/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PERFORMANCE_HPP
#define UNDA22_PERFORMANCE_HPP

#include "ensemble.hpp"
#include "groove.hpp"

namespace unda
{
/*******************************************************************************
 ** One session owns all musical state, voices, timing, echoes and room.
 ** Event offsets divide requests into spans without per-sample clock work.
 ******************************************************************************/
template <int Scale>
class Performance
{
 public:
   // Called by the conductor at the accepted musical boundary.
   bool studio(StudioTone tone) noexcept
   {
      return ensemble_.studio(tone);
   }



   /*******************************************************************************
    ** The caller constructs the complete working set before playback.
    ******************************************************************************/
   explicit Performance(uint64_t seed) noexcept : clock_(seed), plan_(seed)
   {
   }



   /*******************************************************************************
    ** The first unrendered bar downbeat at 120 BPM is the boundary.
    ******************************************************************************/
   uint64_t direct(uint32_t action) noexcept
   {
      constexpr uint64_t duration = 2ULL * UNDA22_SAMPLE_RATE * Scale;
      plan_.request(action);
      return std::max(uint64_t{1}, (clock_.position() + duration - 1) / duration) * duration;
   }



   /*******************************************************************************
    ** Split before each new note. A held note never depends on packet size.
    ******************************************************************************/
   void render(float* output, uint32_t frames) noexcept
   {
      uint32_t rendered = 0;
      auto visit = [&](const Pulse& pulse, uint32_t offset)
      {
         mix(output, offset - rendered);
         rendered = offset;
         start(pulse);
      };
      clock_.advance(frames, visit);
      mix(output, frames - rendered);
   }



   /*******************************************************************************
    ** Pack only the last started pulse into four bytes. The music is unchanged.
    ** From low to high the fields are bass root, pluck, lead and quantized energy.
    ******************************************************************************/
   uint32_t event() const noexcept
   {
      return event_;
   }



   /*******************************************************************************
    ** Describe the phrase being rendered, independent of audio packet size.
    ******************************************************************************/
   uint64_t cue() const noexcept
   {
      return plan_.cue();
   }

 private:
   uint32_t event_ = 0;
   Transport<Scale> clock_;
   PhraseControl plan_;
   Bar bar_;
   Ensemble<Scale> ensemble_;



   /*******************************************************************************
    ** Begin notes on absolute sixteenths, varying tone and placement only
    ** within the score. Thin the pluck when the lead moves to the foreground.
    ******************************************************************************/
   void start(const Pulse& pulse) noexcept
   {
      const auto step = pulse.step();
      if(step == 0)
      {
         bar_ = plan_.next();
      }
      ensemble_.start(pulse, bar_);
      event_ = static_cast<uint32_t>(bar_.chord.bass) | (static_cast<uint32_t>(bar_.pluck[step]) << 8) | (static_cast<uint32_t>(bar_.lead[step]) << 16) | (static_cast<uint32_t>(std::clamp(bar_.energy, 0.0f, 1.0f) * 255.0f) << 24);
   }



   /*******************************************************************************
    ** Both hosts receive the stereo master at the requested synthesis rate.
    ******************************************************************************/
   void mix(float*& output, uint32_t frames) noexcept
   {
      for(uint32_t i = 0; i < frames; ++i)
      {
         const auto sample = ensemble_.next().master;
         *output++ = sample.left;
         *output++ = sample.right;
      }
   }
};
}
#endif
