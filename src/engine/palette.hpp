/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PALETTE_HPP
#define UNDA22_PALETTE_HPP

#include "score.hpp"

namespace unda
{
/*******************************************************************************
 ** Ornaments cannot steal a foreground voice. Alternate the direction and
 ** articulation of the broken chord. Leave occupied subdivisions alone.
 ******************************************************************************/
template <int Scale>
class Palette
{
 public:
   Automation<Scale> automation;

   void start(const Pulse& pulse, const Bar& bar) noexcept
   {
      const auto step = pulse.step();
      if(automation.target().complexity == 50 || step % 2 == 0 || bar.lead[step] || bar.pluck[step])
      {
         return;
      }
      if(automation.target().complexity < 50 && step % 4 != 3)
      {
         return;
      }
      const auto index = (pulse.tick / 2) % bar.chord.outline.size();
      const auto note = bar.chord.outline[automation.target().complexity < 50 ? bar.chord.outline.size() - 1 - index : index];
      if(note)
      {
         arp_.strike({Part::pluck, note, 0.055f, step % 4 == 1 ? -0.27f : 0.27f, automation.target().complexity < 50 ? 0.18f : 0.79f});
      }
   }

   void mix(VoicesMix& parts, const Tone& tone) noexcept
   {
      const auto arp = arp_.next(tone).melody;
      const auto amount = std::abs(tone.complexity) * (1 - 0.45f * tone.familiarity);
      const auto level = 1 + 0.55f * tone.melody;
      parts.melody.left = level * (parts.melody.left + amount * arp.left);
      parts.melody.right = level * (parts.melody.right + amount * arp.right);

      // Independent bands of seeded air, following the pad into the room.
      const auto air = 0.026f * std::abs(tone.emotion) * (1 + 0.45f * tone.motion);
      parts.pad.left += air * left_.next(tone.emotion);
      parts.pad.right += air * right_.next(tone.emotion);
   }

 private:
   struct Air
   {
      uint32_t state;
      float high = 0;
      float low = 0;

      float next(float color) noexcept
      {
         state = state * 1664525u + 1013904223u;
         const float noise = static_cast<float>(state >> 8) / 8388608 - 1;
         high += response<Scale>(0.16f + 0.09f * color) * (noise - high);
         low += response<Scale>(0.035f) * (high - low);
         return high - low;
      }
   };

   Voices<Scale, 12> arp_;
   Air left_{132};
   Air right_{461};
};
}
#endif
