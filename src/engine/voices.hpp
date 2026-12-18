/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_VOICES_HPP
#define UNDA22_VOICES_HPP

#include "rhythm.hpp"

#include <initializer_list>

namespace unda
{
using Voicing = std::array<int, 5>;



/*******************************************************************************
 ** Each role has its own attack, spectrum, stereo spread and decay.
 ******************************************************************************/
enum class Part : uint8_t
{
   pad,
   pluck,
   lead
};



/*******************************************************************************
 ** A note retains its instrument through the end of its release. The next
 ** phrase can change the foreground without retuning notes in flight.
 ******************************************************************************/
enum class Instrument : uint8_t
{
   saw,
   keys,
   glass,
   sustain
};



/*******************************************************************************
 ** Gain and pan express a musical accent. Color changes the filter contour.
 ******************************************************************************/
struct Note
{
   Part part;
   int midi;
   float gain;
   float pan;
   float color;
   Instrument instrument = Instrument::saw;
};



/*******************************************************************************
 ** Keep pads out of the ping-pong send so individual answers stay distinct.
 ******************************************************************************/
struct VoicesMix
{
   Stereo pad;
   Stereo melody;
};



/*******************************************************************************
 ** Fourteen partials below 19 kHz at the top of the score (E6 plus detune).
 ** Taper the upper harmonics to soften the edge of the saw.
 ******************************************************************************/
struct Wave
{
   static constexpr size_t length = 4096;
   std::array<float, length + 1> table{};



   /*******************************************************************************
    ** Build once. The last sample repeats the first for interpolation.
    ******************************************************************************/
   explicit Wave(std::initializer_list<double> partials = {}) noexcept
   {
      constexpr size_t limit = 14;
      const auto count = partials.size() ? std::min(limit, partials.size()) : limit;
      for(size_t i = 0; i < length; ++i)
      {
         double sum = 0;
         for(size_t harmonic = 1; harmonic <= count; ++harmonic)
         {
            const auto n = static_cast<double>(harmonic);
            const auto sine = std::sin(tau * n * static_cast<double>(i) / length);
            sum += partials.size() ? partials.begin()[harmonic - 1] * sine : (1 - n * n / 225.0) * sine / n;
         }
         table[i] = static_cast<float>(sum * 0.52);
      }
   }



   /*******************************************************************************
    ** The oscillator wraps to a phase in [0, 1) before reading.
    ******************************************************************************/
   float read(double phase) const noexcept
   {
      const auto scaled = phase * length;
      const auto index = static_cast<size_t>(scaled);
      const auto fraction = static_cast<float>(scaled - static_cast<double>(index));
      return table[index] + (table[index + 1] - table[index]) * fraction;
   }
};

/*******************************************************************************
 ** Keep the original tapered saw for the rhythm of the pluck and upper
 ** doublings. Keys favor the fundamental, glass the fourth and eighth,
 ** and the sustained lead the odd harmonics.
 ******************************************************************************/
inline const std::array waves{
   Wave{},
   Wave{1.24, 0.22, 0.13, 0.04, 0, 0.035},
   Wave{1.07, 0.08, 0.01, 0.26, 0.04, 0, 0, 0.09},
   Wave{1.04, 0.15, 0.47, 0.07, 0.24, 0.03, 0.14, 0.01, 0.07}};



/*******************************************************************************
 ** A note owns three softly detuned oscillators, two filter stages and an
 ** envelope. The pad follows chord changes. Shorter notes end on their own.
 ******************************************************************************/
template <int Scale>
struct Voice
{
   Note note{};
   std::array<double, 3> phase{};
   double rate = 0;
   double spread = 0;
   float envelope = 0;
   float attack = 0;
   float decay = 0;
   float brightness = 0;
   float focus = 0;
   float width = 0;
   float width_target = 0;
   Stereo pole;
   Stereo low;
   bool held = false;



   /*******************************************************************************
    ** Start on an idle slot only. A slow rise and phase offsets avoid
    ** a discontinuity and keep simultaneous notes from lining up.
    ******************************************************************************/
   void begin(Note input) noexcept
   {
      *this = {};
      note = input;
      const bool pad = note.part == Part::pad;
      const bool lead = note.part == Part::lead;
      held = pad;
      rate = increment<Scale>(note.midi);
      spread = pad ? 0.0033 : (lead ? 0.0048 : 0.0017);
      phase = {cycle(rate * 281 * Scale), cycle(rate * 151 * Scale), cycle(rate * 397 * Scale)};
      focus = static_cast<float>(tau * rate);
      brightness = pad ? 0.0f : 1.0f;
      decay = pad ? 1.0f : (lead ? 0.999966f : 0.999895f + note.color * 0.000021f);
      attack = pad ? 0.000072f : (lead ? 0.00072f : 0.015f);
      switch(note.instrument)
      {
      case Instrument::keys:
         spread = 0.00065;
         attack = 0.004f;
         decay = 0.99994f;
         note.gain *= 0.87f;
         break;
      case Instrument::glass:
         spread = 0.0022;
         attack = 0.014f;
         decay = 0.999925f;
         note.gain *= 0.94f;
         break;
      case Instrument::sustain:
         spread = 0.0041;
         attack = 0.00029f;
         decay = 0.999957f;
         note.gain *= 1.12f;
         break;
      case Instrument::saw:
         break;
      }
      if constexpr(Scale == 2)
      {
         decay = std::sqrt(decay);
      }
      width_target = pad ? 0.42f + note.color * 0.41f : (lead ? 0.52f : 0.30f);
   }



   /*******************************************************************************
    ** Approach a new pad color without resetting envelope or oscillator phase.
    ******************************************************************************/
   void sustain(float color) noexcept
   {
      held = true;
      note.color = color;
      width_target = 0.42f + color * 0.41f;
   }



   /*******************************************************************************
    ** The coupled low-pass stages close faster than the amplitude envelope.
    ** Release the slot below the audible floor, well before denormal values.
    ******************************************************************************/
   Stereo next() noexcept
   {
      const bool pad = note.part == Part::pad;
      const bool lead = note.part == Part::lead;
      const auto& wave = waves[static_cast<size_t>(note.instrument)];
      const auto target = (!pad || held) ? note.gain : 0.0f;
      envelope += (target - envelope) * response<Scale>(held ? attack : std::max(attack, 0.00014f));
      note.gain *= decay;
      width += (width_target - width) * response<Scale>(0.00020f);
      brightness += ((pad ? note.color : 0.0f) - brightness) * response<Scale>(pad || lead ? 0.00009f : 0.00032f);
      const float cutoff = pad ? 0.034f / Scale + focus * (1.15f + 1.45f * brightness)
                               : (lead ? 0.056f / Scale + focus * (0.95f + (1.25f + 1.9f * note.color) * brightness)
                                       : 0.022f / Scale + focus * (0.72f + (5.2f + 4.2f * note.color) * brightness));
      const auto filter = cutoff / (1 + 0.65f * cutoff);
      phase[0] = cycle(phase[0] + rate);
      phase[1] = cycle(phase[1] + rate * (1 - spread));
      phase[2] = cycle(phase[2] + rate * (1 + spread * 1.071));
      const auto a = wave.read(phase[1]);
      const auto b = wave.read(phase[2]);
      const auto mid = 0.64f * wave.read(phase[0]) + 0.52f * (a + b);
      const auto side = 0.52f * width * (a - b);
      pole.left += filter * (mid + side - pole.left);
      pole.right += filter * (mid - side - pole.right);
      low.left += filter * (pole.left - low.left);
      low.right += filter * (pole.right - low.right);
      if(!held && envelope < 0.000001f && target < 0.000001f)
      {
         note.midi = 0;
      }
      return {low.left * (1 - note.pan) * envelope, low.right * (1 + note.pan) * envelope};
   }
};



/*******************************************************************************
 ** The score caps attacks below capacity. Under overload omit an ornament
 ** instead of cutting an audible voice or allocating on the render thread.
 ******************************************************************************/
template <int Scale = 1>
class Voices
{
 public:
   /*******************************************************************************
    ** Release only notes absent from the next voicing. Retain common tones.
    ******************************************************************************/
   void chord(const Voicing& notes, float color) noexcept
   {
      for(auto& voice : pool_)
      {
         voice.held = false;
      }
      for(const auto midi : notes)
      {
         if(midi == 0)
         {
            continue;
         }
         auto existing = std::find_if(pool_.begin(), pool_.end(), [midi](const Voice<Scale>& v)
                                      { return v.note.part == Part::pad && v.note.midi == midi; });
         if(existing != pool_.end())
         {
            existing->sustain(color);
         }
         else
         {
            strike({Part::pad, midi, midi < 54 ? 0.064f : 0.081f, 0, color});
         }
      }
   }



   /*******************************************************************************
    ** Report overflow so stress tests can prove the production score fits.
    ******************************************************************************/
   bool strike(Note note) noexcept
   {
      for(auto& voice : pool_)
      {
         if(voice.note.midi == 0)
         {
            voice.begin(note);
            return true;
         }
      }
      return false;
   }



   /*******************************************************************************
    ** Accumulate stereo samples in a stable order across host block sizes.
    ******************************************************************************/
   VoicesMix next() noexcept
   {
      VoicesMix result;
      for(auto& voice : pool_)
      {
         if(voice.note.midi != 0)
         {
            auto& bus = voice.note.part == Part::pad ? result.pad : result.melody;
            const auto sample = voice.next();
            bus.left += sample.left;
            bus.right += sample.right;
         }
      }
      return result;
   }

 private:
   std::array<Voice<Scale>, 48> pool_{};
};
}
#endif
