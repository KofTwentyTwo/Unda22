/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PERFORMANCE_HPP
#define UNDA22_PERFORMANCE_HPP

#include "arrangement.hpp"
#include "ensemble.hpp"

namespace unda
{
/*******************************************************************************
 ** One session owns all musical state, voices, timing, echoes and room.
 ** Event offsets divide requests into spans without per-sample clock work.
 ******************************************************************************/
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

 private:
   Transport clock_;
   Arrangement plan_;
   Bar bar_;
   Ensemble ensemble_;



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
   }



   /*******************************************************************************
    ** Both hosts receive exactly the same 48 kHz stereo master.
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
