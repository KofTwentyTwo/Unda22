/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_ENSEMBLE_HPP
#define UNDA22_ENSEMBLE_HPP

#include "master.hpp"
#include "score.hpp"

namespace unda
{
/*******************************************************************************
 ** Both views come from one performance. Only the reference master leaves
 ** the music library. The test recorder can also inspect the dry sum.
 ******************************************************************************/
struct MixFrame
{
   Stereo dry;
   Stereo master;
};



/*******************************************************************************
 ** A single set of instruments survives phrase boundaries and score changes.
 ******************************************************************************/
template <int Scale = 1>
class Ensemble
{
 public:
   /*******************************************************************************
    ** Give the lead the foreground. During the crest a quiet higher octave
    ** answers it. Do not stack another pluck doubling on the same subdivision.
    ******************************************************************************/
   void start(const Pulse& pulse, const Bar& bar) noexcept
   {
      const auto step = pulse.step();
      const float energy = bar.energy;
      if(step == 0)
      {
         voices_.chord(bar.chord.pad, energy);
      }
      rhythm_.start(bar.chord.bass, pulse, energy);
      const float pan = static_cast<float>(pulse.timbre % 101) * 0.0016f - 0.08f;
      const float shade = static_cast<float>(pulse.timbre / 101 % 101) * 0.0008f;
      const int lead = bar.lead[step];
      if(const auto midi = bar.pluck[step])
      {
         const auto accent = step == 0 || step == 6 ? 1.0f : 0.78f;
         const float level = lead == 0 ? 0.199f : 0.105f;
         const auto instrument = bar.instrument == Instrument::sustain ? Instrument::saw : bar.instrument;
         voices_.strike({Part::pluck, midi, level * accent, pan, energy + shade, instrument});
         if(bar.upper_pluck(step))
         {
            voices_.strike({Part::pluck, midi + 12, 0.053f, -0.17f, 0.14f});
         }
      }
      if(lead)
      {
         const float strength = std::clamp((energy - 0.24f) * 1.8f, 0.12f, 1.0f);
         const bool sustained = bar.instrument == Instrument::sustain;
         const auto instrument = sustained ? Instrument::sustain : Instrument::saw;
         voices_.strike({Part::lead, lead, 0.149f * (sustained ? std::max(0.72f, strength) : strength), -pan, energy, instrument});
         if(bar.upper_lead(step))
         {
            voices_.strike({Part::lead, lead + 12, 0.021f, -0.21f, 0.25f});
         }
      }
   }



   /*******************************************************************************
    ** Preserving the same state for both buses allows level-matched comparisons.
    ******************************************************************************/
   MixFrame next() noexcept
   {
      const auto groove = rhythm_.next();
      const auto parts = voices_.next();
      const auto mono = groove.kick + groove.bass;
      const Stereo dry{mono + groove.drums.left + parts.pad.left + parts.melody.left,
                       mono + groove.drums.right + parts.pad.right + parts.melody.right};
      return {dry, master_.process(groove, parts)};
   }

 private:
   Voices<Scale> voices_;
   Rhythm<Scale> rhythm_;
   Master<Scale> master_;
};
}
#endif
