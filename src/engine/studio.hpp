/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_STUDIO_HPP
#define UNDA22_STUDIO_HPP

#include "score.hpp"

namespace unda
{
constexpr uint64_t original = 0x3232323232323232ULL;

inline int control(uint64_t tone, unsigned index) noexcept
{
   return static_cast<int>((tone >> (8 * index)) & 255);
}

inline bool valid_tone(uint64_t tone) noexcept
{
   for(unsigned index = 0; index < 8; ++index)
   {
      if(control(tone, index) > 100)
      {
         return false;
      }
   }
   return true;
}

// Leave the score clock and master alone. Only alter future note decisions.
inline void arrange(Bar& bar, uint64_t tone, const Pulse& pulse, uint64_t end) noexcept
{
   if(tone != original)
   {
      const auto offset = [tone](unsigned index)
      { return control(tone, index) - 50; };
      bar.energy = std::clamp(bar.energy + 0.004f * static_cast<float>(offset(0)), 0.1f, 0.95f);
      // Choose a related inversion or an alternate bass pulse at the phrase seam.
      // Keep the chord tones from the score so adjacent bars still share common notes.
      if(offset(6) > 20 && pulse.bar() % 4 == 2)
      {
         bar.chord.bass = bar.chord.outline[2] - 24;
      }
      if(offset(6) < -15 && pulse.bar() % 4 == 3)
      {
         bar.chord.bass = bar.chord.outline[1] - 24;
      }
      const auto variation = offset(5) - offset(7);
      for(size_t i = 0; i < 16; ++i)
      {
         const auto roll = static_cast<int>(choice(pulse.melody, i, Lane::melody) % 50);
         const auto note = bar.chord.outline[(i + pulse.bar()) % 5];
         if(roll < -offset(1))
            bar.lead[i] = 0;
         else if(i % 4 == 2 && roll < offset(1))
            bar.lead[i] = note;
         if(roll < -offset(4))
            bar.pluck[i] = 0;
         else if(i % 2 && roll < offset(4))
            bar.pluck[i] = note;
         if(offset(4) >= 20 && i % 4 == 3 && !bar.lead[i])
         {
            bar.pluck[i] = bar.chord.outline[0];
         }
         if(variation > roll && bar.lead[i])
            bar.lead[i] = note;
         if(variation < -roll && bar.lead[i])
            bar.lead[i] = bar.chord.outline[i % 5];
         if(offset(2) > 0 && roll < offset(2) && bar.pluck[i] > 65)
            bar.pluck[i] -= 12;
         if(offset(2) < 0 && roll < -offset(2) && bar.pluck[i] && bar.pluck[i] < 65)
            bar.pluck[i] += 12;
         if(bar.lead[i] && roll < std::abs(offset(6)))
            bar.lead[i] = bar.chord.outline[offset(6) > 0 ? 2 : 0];
      }
      if(offset(3) > 0)
         bar.chord.pad[0] = std::max(36, bar.chord.pad[0] - 12);
      if(offset(3) < 0)
         bar.chord.pad[0] = bar.chord.pad[1];
   }
   if(end)
   {
      const float fraction = static_cast<float>(pulse.frame) / static_cast<float>(end);
      const float shape = fraction < 0.15f ? 0.3f + 3.0f * fraction : fraction < 0.7f ? 0.75f
         : fraction < 0.9f                                                            ? 0.75f + (fraction - 0.7f) * 1.25f
                                                                                      : std::max(0.1f, (1.0f - fraction) * 10.0f);
      bar.energy *= shape;
      if(fraction >= 0.95f)
         bar.lead.fill(0);
      if(fraction >= 0.98f)
         bar.pluck.fill(0);
   }
}
}
#endif
