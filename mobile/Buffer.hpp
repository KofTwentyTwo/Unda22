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
   static constexpr uint32_t capacity = 16384;
   const uint32_t depth_;
   const uint32_t ramp_;
   float level_ = 0;
   float target_ = 0;
   uint32_t remaining_ = 0;
   std::atomic<uint64_t> sequence_{0};
   std::atomic<uint64_t> captureStart_{0};
   std::array<std::atomic<float>, capacity * 2> monitor_{};
   std::array<float, capacity> left_{};
   std::array<float, capacity> right_{};
   std::array<uint32_t, capacity / 512> events_{};
   std::atomic<uint64_t> written_{0};
   std::atomic<uint64_t> read_{0};



 public:
   std::array<uint64_t, capacity / 512> cues{};
   std::atomic<uint64_t> cue{0};
   std::atomic<bool> metering{false};
   std::atomic<float> gain{0};
   std::atomic<uint32_t> underruns{0};
   std::atomic<uint32_t> event{0};



   explicit Buffer(uint32_t rate) noexcept : depth_(rate == 96000 ? capacity : capacity / 2), ramp_(rate == 96000 ? 480 : 240) {}



   // Called with the previous graph stopped, before starting a new one.
   void fadeIn() noexcept
   {
      level_ = 0;
      target_ = 0;
      remaining_ = 0;
   }



   // An overlapping device write invalidates the picture. Never wait on audio.
   bool snapshot(float* samples, size_t frames) const noexcept
   {
      const auto sequence = sequence_.load();
      if((sequence & 1U) || frames > capacity / 2)
      {
         return false;
      }
      const auto end = consumed();
      if(end < captureStart_.load() + frames)
      {
         return false;
      }
      const auto first = (end + capacity - frames) % capacity;
      for(size_t i = 0; i < frames * 2; ++i)
      {
         samples[i] = monitor_[(first * 2 + i) % monitor_.size()].load(std::memory_order_acquire);
      }
      return sequence_.load() == sequence;
   }



   uint64_t consumed() const noexcept
   {
      return read_.load();
   }



   bool fill(Source& source) noexcept
   {
      constexpr uint32_t block = 512;
      const auto start = written_.load();
      const auto available = depth_ - (start - read_.load());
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
      const auto requested = gain.load();
      if(requested != target_)
      {
         target_ = requested;
         remaining_ = ramp_;
      }
      sequence_.fetch_add(1);
      for(uint64_t offset = 0; offset < copied; ++offset)
      {
         const auto index = (start + offset) % capacity;
         if(remaining_)
         {
            level_ += (target_ - level_) / static_cast<float>(remaining_);
            --remaining_;
         }
         left[offset] = left_[index] * level_;
         right[offset] = right_[index] * level_;
         if(capture)
         {
            monitor_[index * 2].store(left_[index], std::memory_order_release);
            monitor_[index * 2 + 1].store(right_[index], std::memory_order_release);
         }
      }
      if(copied)
      {
         cue.store(cues[((start + copied - 1) % capacity) / 512]);
         event.store(events_[((start + copied - 1) % capacity) / 512]);
      }
      if(!capture)
      {
         captureStart_.store(start + copied);
      }
      read_.store(start + copied);
      sequence_.fetch_add(1);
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
