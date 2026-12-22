/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_MOBILE_BUFFER_HPP
#define UNDA22_MOBILE_BUFFER_HPP

#include "Playback.hpp"

namespace mobile
{
/*******************************************************************************
 ** A single producer fills bounded blocks. The device consumes arbitrary
 ** quanta without calling the engine, allocating, locking or waiting.
 ******************************************************************************/
class Buffer
{
   static constexpr uint32_t capacity = 8192;
   std::array<float, capacity> left_{};
   std::array<float, capacity> right_{};
   std::array<uint32_t, capacity / 512> events_{};
   std::atomic<uint64_t> written_{0};
   std::atomic<uint64_t> read_{0};



 public:
   std::array<uint64_t, capacity / 512> cues{};
   std::atomic<uint64_t> cue{0};
   std::atomic<bool> metering{false};
   std::array<std::atomic<float>, capacity * 2> monitor{};
   std::atomic<uint32_t> underruns{0};
   std::atomic<uint32_t> event{0};



   uint64_t consumed() const noexcept
   {
      return read_.load();
   }



   bool fill(Source& source) noexcept
   {
      constexpr uint32_t block = 512;
      const auto start = written_.load();
      const auto available = capacity - (start - read_.load());
      for(uint64_t offset = 0; offset + block <= available; offset += block)
      {
         const auto index = (start + offset) % capacity;
         if(!source.render(left_.data() + index, right_.data() + index, block))
         {
            return false;
         }
         cues[index / block] = source.cue.load();
         events_[index / block] = source.event.load();
         written_.store(start + offset + block);
      }
      return true;
   }



   struct Stereo
   {
      float* left;
      float* right;
   };



   bool consume(Stereo output, uint32_t count) noexcept
   {
      const auto [left, right] = output;
      const auto start = read_.load();
      const auto copied = std::min<uint64_t>(written_.load() - start, count);
      const bool capture = metering.load();
      for(uint64_t offset = 0; offset < copied; ++offset)
      {
         const auto index = (start + offset) % capacity;
         left[offset] = left_[index];
         right[offset] = right_[index];
         if(capture)
         {
            monitor[index * 2].store(left[offset], std::memory_order_relaxed);
            monitor[index * 2 + 1].store(right[offset], std::memory_order_relaxed);
         }
      }
      if(copied)
      {
         cue.store(cues[((start + copied - 1) % capacity) / 512]);
         event.store(events_[((start + copied - 1) % capacity) / 512]);
      }
      read_.store(start + copied);
      if(copied < count)
      {
         std::fill(left + copied, left + count, 0.0F);
         std::fill(right + copied, right + count, 0.0F);
         underruns.fetch_add(1);
      }
      return copied != 0;
   }
};
}

#endif
