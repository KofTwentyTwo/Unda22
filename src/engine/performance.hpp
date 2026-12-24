/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PERFORMANCE_HPP
#define UNDA22_PERFORMANCE_HPP

#include "ensemble.hpp"
#include "groove.hpp"
#include "studio.hpp"
#include <span>
#if __has_include("studio_tone.hpp")
#   include "studio_tone.hpp"
#endif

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

   void configure(uint64_t tone, uint64_t end, bool buffered) noexcept
   {
      requested_ = tone;
      end_ = end;
      fade_end_ = buffered ? 0 : end;
   }

   uint64_t active() const noexcept
   {
      return active_;
   }

   void restore(uint32_t bars, std::span<const uint32_t> actions, uint64_t tone) noexcept
   {
      size_t next = 0;
      for(uint32_t bar = 0; bar < bars; ++bar)
      {
         if(next < actions.size() && (actions[next] >> 2) == bar)
         {
            plan_.request(actions[next++] & 3);
         }
         plan_.next();
      }
      clock_.seek(bars * 16ULL);
      frame_ = clock_.position();
      apply(tone);
      requested_ = tone;
   }

 private:
   uint64_t active_ = original;
   uint64_t requested_ = original;
   uint64_t end_ = 0;
   uint64_t fade_end_ = 0;
   uint64_t frame_ = 0;
   float envelope_ = 1.0f;

   void apply(uint64_t tone) noexcept
   {
      active_ = tone;
#if __has_include("studio_tone.hpp")
      studio(StudioTone{control(tone, 0), control(tone, 1), control(tone, 2), control(tone, 3),
                        control(tone, 4), control(tone, 5), control(tone, 6), control(tone, 7)});
#endif
   }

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
         if(plan_.phrase_start() && requested_ != active_)
            apply(requested_);
         arrange(bar_, active_, pulse, end_);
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
         constexpr float step = 1.0f / (4 * UNDA22_SAMPLE_RATE * Scale);
         const float target = fade_end_ ? static_cast<float>(fade_end_ - std::min(frame_, fade_end_)) * step : 1.0f;
         envelope_ = std::min({1.0f, target, envelope_ + step});
         *output++ = sample.left * envelope_;
         *output++ = sample.right * envelope_;
         ++frame_;
      }
   }
};
}
#endif
