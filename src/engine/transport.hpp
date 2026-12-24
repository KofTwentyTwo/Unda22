/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_TRANSPORT_HPP
#define UNDA22_TRANSPORT_HPP

#include <unda22/engine.h>

#include <algorithm>
#include <array>

namespace unda
{
inline constexpr uint32_t engine_revision = UNDA22_ENGINE_REVISION;
inline constexpr uint32_t content_revision = UNDA22_CONTENT_REVISION;



/*******************************************************************************
 ** Address randomness by musical position and lane. Adding a timbre choice
 ** never advances the melody. Use the SplitMix64 finalizer with unsigned wrap.
 ******************************************************************************/
enum class Lane : uint8_t
{
   melody = 1,
   rhythm,
   timbre
};



/*******************************************************************************
 ** Fixed integer arithmetic keeps traces independent of standard library RNGs.
 ******************************************************************************/
inline uint32_t choice(uint64_t seed, uint64_t tick, Lane lane) noexcept
{
   uint64_t x = seed + (tick * 4 + static_cast<uint64_t>(lane)) * UINT64_C(0x9e3779b97f4a7c15);
   x = (x ^ (x >> 30)) * UINT64_C(0xbf58476d1ce4e5b9);
   x = (x ^ (x >> 27)) * UINT64_C(0x94d049bb133111eb);
   return static_cast<uint32_t>((x ^ (x >> 31)) >> 32);
}



/*******************************************************************************
 ** All times count frames from the session start. A tick is one sixteenth.
 ******************************************************************************/
struct Pulse
{
   uint64_t frame;
   uint64_t tick;
   uint32_t melody;
   uint32_t rhythm;
   uint32_t timbre;



   /*******************************************************************************
    ** Musical coordinates are zero based, including the bar within the score.
    ******************************************************************************/
   uint64_t bar() const noexcept
   {
      return tick / 16;
   }



   /*******************************************************************************
    ** Quarter note within a 4/4 bar.
    ******************************************************************************/
   uint32_t beat() const noexcept
   {
      return step() / 4;
   }



   /*******************************************************************************
    ** Sixteenth within a bar.
    ******************************************************************************/
   uint32_t step() const noexcept
   {
      return static_cast<uint32_t>(tick % 16);
   }



   /*******************************************************************************
    ** Compare the musical fields, independent of structure padding.
    ******************************************************************************/
   bool operator==(const Pulse&) const = default;
};



/*******************************************************************************
 ** Express tempo separately so it cannot be interchanged with a session seed.
 ******************************************************************************/
struct Tempo
{
   uint32_t bpm = 120;
};



/*******************************************************************************
 ** The bounded queue serves offline and live consumers without allocation.
 ******************************************************************************/
template <int Scale = 1>
class Transport
{
 public:
   /*******************************************************************************
    ** Clamp internal tempo experiments to the supported clock range.
    ******************************************************************************/
   explicit Transport(uint64_t seed = 80731, Tempo tempo = {}) noexcept
       : tempo_(std::clamp(tempo.bpm, 60u, 180u))
   {
      restart(seed);
   }



   /*******************************************************************************
    ** Rebuild a bounded eight-bar horizon without retaining any old events.
    ******************************************************************************/
   void restart(uint64_t seed) noexcept
   {
      seed_ = seed;
      seek(0);
   }



   void seek(uint64_t first_tick) noexcept
   {
      cursor_ = 0;
      for(size_t index = 0; index < events_.size(); ++index)
      {
         events_[index] = plan(first_tick + index);
      }
      position_ = events_[0].frame;
   }



   /*******************************************************************************
    ** A consumer can reconstruct the absolute frame from a block-relative offset.
    ******************************************************************************/
   uint64_t position() const noexcept
   {
      return position_;
   }



   /*******************************************************************************
    ** Keep the block origin stable throughout the visit, even across phrases.
    ******************************************************************************/
   template <typename Consume>
   void advance(uint32_t frames, Consume&& consume) noexcept
   {
      const auto end = position_ + frames;
      while(events_[cursor_].frame < end)
      {
         auto& next = events_[cursor_];
         consume(next, static_cast<uint32_t>(next.frame - position_));
         next = plan(next.tick + events_.size());
         cursor_ = (cursor_ + 1) % events_.size();
      }
      position_ = end;
   }

 private:
   uint64_t seed_;
   uint32_t tempo_;
   uint64_t position_ = 0;
   size_t cursor_ = 0;
   std::array<Pulse, 128> events_{};



   /*******************************************************************************
    ** Divide before multiplying. Keep fractional frames in the absolute tick,
    ** so the rounding error is always less than one frame and never accumulates.
    ******************************************************************************/
   Pulse plan(uint64_t tick) const noexcept
   {
      constexpr uint64_t scale = UNDA22_SAMPLE_RATE * Scale * 60 / 4;
      const auto frame = tick / tempo_ * scale + (tick % tempo_) * scale / tempo_;
      return {frame, tick, choice(seed_, tick, Lane::melody), choice(seed_, tick, Lane::rhythm), choice(seed_, tick, Lane::timbre)};
   }
};
}
#endif
