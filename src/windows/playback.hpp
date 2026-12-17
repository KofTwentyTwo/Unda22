/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PLAYBACK_HPP
#define UNDA22_PLAYBACK_HPP

#include <unda22/player.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <span>

namespace unda
{
static_assert(std::atomic<uint64_t>::is_always_lock_free && std::atomic<float>::is_always_lock_free);



/*******************************************************************************
 ** Keep four seconds of tagged sixteenths, longer than the maximum queue.
 ** A single atomic word couples the musical event to its position in the score.
 ******************************************************************************/
class EventHistory
{
 public:
   /*******************************************************************************
    ** Publish before making the corresponding audio packet readable.
    ******************************************************************************/
   void publish(uint64_t end, uint32_t event) noexcept
   {
      const auto tick = (end - 1) / 6000;
      events_[tick % events_.size()].store((tick << 32) | event);
   }



   /*******************************************************************************
    ** Ignore a stale slot if a slow observer has fallen behind the producer.
    ******************************************************************************/
   uint32_t at(uint64_t submitted) const noexcept
   {
      if(!submitted)
      {
         return 0;
      }
      const auto tick = (submitted - 1) / 6000;
      const auto word = events_[tick % events_.size()].load();
      return (word >> 32) == static_cast<uint32_t>(tick) ? static_cast<uint32_t>(word) : 0u;
   }

 private:
   std::array<std::atomic<uint64_t>, 32> events_{};
};



/*******************************************************************************
 ** A volume change or pause interpolates over 5 ms. It never changes the
 ** producer's mix or moves the read position after the fade reaches silence.
 ******************************************************************************/
struct Ramp
{
   float level = 0;
   float target = 0;
   float step = 0;
   uint32_t remaining = 0;



   /*******************************************************************************
    ** Update the slope only when the target actually changes.
    ******************************************************************************/
   void aim(float value) noexcept
   {
      if(target != value)
      {
         target = value;
         remaining = 240;
         step = (target - level) / 240;
      }
   }



   /*******************************************************************************
    ** Snap to the exact requested gain at the end of a ramp.
    ******************************************************************************/
   float advance() noexcept
   {
      if(remaining)
      {
         --remaining;
         level = remaining ? level + step : target;
      }
      return level;
   }
};



/*******************************************************************************
 ** Prepare without consuming so an invalidated device can reject a packet.
 ******************************************************************************/
struct Packet
{
   Ramp ramp;
   size_t frames = 0;
   bool starved = false;
};



/*******************************************************************************
 ** Single writer, single reader. Only the reader touches the active ramp.
 ** A release store publishes the samples before another thread can use them.
 ******************************************************************************/
class Playback
{
 public:
   static constexpr size_t capacity = 131072;



   /*******************************************************************************
    ** One producer fills whole stereo packets. Reject rather than overwrite.
    ******************************************************************************/
   bool push(std::span<const float> samples) noexcept
   {
      const auto frames = samples.size() / 2;
      const auto head = write_.load(std::memory_order_relaxed);
      if(samples.size() % 2 || frames > capacity - (head - read_.load(std::memory_order_acquire)))
      {
         return false;
      }
      const auto begin = (head % capacity) * 2;
      const auto first = std::min(samples.size(), buffer_.size() - begin);
      std::ranges::copy(samples.first(first), std::span{buffer_}.subspan(begin).begin());
      std::ranges::copy(samples.subspan(first), buffer_.begin());
      write_.store(head + frames, std::memory_order_release);
      return true;
   }



   /*******************************************************************************
    ** The output thread handles only bounded copies and gain, never synthesis.
    ** Silence any unfilled area and count only an actual shortage during play.
    ******************************************************************************/
   Packet prepare(std::span<float> stereo) const noexcept
   {
      const auto command = state();
      const bool playing = command == UNDA22_PLAYING;
      Packet packet{command == UNDA22_DEVICE_LOST ? Ramp{} : ramp_};
      packet.ramp.aim(playing ? gain_.load() : 0.0f);
      const auto tail = read_.load(std::memory_order_relaxed);
      const auto count = write_.load(std::memory_order_acquire) - tail;
      const auto requested = stereo.size() / 2;
      while(packet.frames < requested && packet.frames < count && (playing || packet.ramp.level > 0))
      {
         const auto from = ((tail + packet.frames) % capacity) * 2;
         const auto to = packet.frames * 2;
         const auto gain = packet.ramp.advance();
         stereo[to] = buffer_[from] * gain;
         stereo[to + 1] = buffer_[from + 1] * gain;
         ++packet.frames;
      }
      std::ranges::fill(stereo.subspan(packet.frames * 2), 0.0f);
      if(packet.frames < requested)
      {
         packet.starved = playing;
         packet.ramp = {};
      }
      return packet;
   }



   /*******************************************************************************
    ** Only a successful endpoint submission transfers ownership to the producer.
    ******************************************************************************/
   void commit(const Packet& packet) noexcept
   {
      ramp_ = packet.ramp;
      if(packet.starved)
      {
         ++underruns_;
      }
      read_.fetch_add(packet.frames, std::memory_order_release);
   }



   /*******************************************************************************
    ** Reset the gain on the audio thread before opening a replacement device.
    ******************************************************************************/
   void disconnect() noexcept
   {
      ramp_ = {};
   }



   /*******************************************************************************
    ** A paused command remains pending until the output ramp finishes.
    ******************************************************************************/
   bool quiet() const noexcept
   {
      return ramp_.level == 0;
   }



   /*******************************************************************************
    ** A fresh play is the only route out of the loss state.
    ******************************************************************************/
   void play() noexcept
   {
      state_.store(UNDA22_PLAYING);
   }



   /*******************************************************************************
    ** Only a paused player can resume. The route restriction and state
    ** transition must be one atomic operation with respect to device loss.
    ******************************************************************************/
   bool resume() noexcept
   {
      uint32_t paused = UNDA22_PAUSED;
      return state_.compare_exchange_strong(paused, resume_only);
   }



   /*******************************************************************************
    ** Only an explicit Play can select a replacement endpoint.
    ******************************************************************************/
   bool accepts(bool same_device) const noexcept
   {
      const auto command = state_.load();
      return command == UNDA22_PLAYING || (command == resume_only && same_device);
   }



   /*******************************************************************************
    ** Never clear a device fault with a delayed pause.
    ******************************************************************************/
   void pause() noexcept
   {
      auto command = state_.load();
      if(command == UNDA22_PLAYING || command == resume_only)
      {
         state_.compare_exchange_strong(command, UNDA22_PAUSED);
      }
   }



   /*******************************************************************************
    ** Notify the renderer and require an intentional play request.
    ******************************************************************************/
   void lost() noexcept
   {
      state_.store(UNDA22_DEVICE_LOST);
   }



   /*******************************************************************************
    ** The owning C boundary rejects invalid gains.
    ******************************************************************************/
   void volume(float value) noexcept
   {
      gain_.store(value);
   }



   /*******************************************************************************
    ** Return the requested transport state.
    ******************************************************************************/
   uint32_t state() const noexcept
   {
      const auto command = state_.load();
      return command == resume_only ? UNDA22_PLAYING : command;
   }



   /*******************************************************************************
    ** Return the consumed frame count.
    ******************************************************************************/
   uint64_t position() const noexcept
   {
      return read_.load();
   }



   /*******************************************************************************
    ** An observer can sample the counters across a concurrent transfer.
    ******************************************************************************/
   uint32_t available() const noexcept
   {
      const auto tail = read_.load();
      const auto head = write_.load();
      return static_cast<uint32_t>(std::min(capacity, head - tail));
   }



   /*******************************************************************************
    ** Count packets that needed silence while actively playing.
    ******************************************************************************/
   uint64_t underruns() const noexcept
   {
      return underruns_.load();
   }

 private:
   static constexpr uint32_t resume_only = 3;
   std::atomic<uint64_t> write_{0};
   std::array<float, capacity * 2> buffer_{};
   std::atomic<uint64_t> read_{0};
   std::atomic<uint64_t> underruns_{0};
   std::atomic<uint32_t> state_{UNDA22_PAUSED};
   std::atomic<float> gain_{0.2f};
   Ramp ramp_;
};
}
#endif
