/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_DIRECTIONS_HPP
#define UNDA22_DIRECTIONS_HPP

#include <unda22/engine.h>

#include <array>
#include <atomic>

namespace unda
{
/*******************************************************************************
 ** The UI publishes one request. The producer schedules it and reports the
 ** result only when the consumer reaches the corresponding musical transition.
 ******************************************************************************/
class Directions
{
 public:
   /*******************************************************************************
    ** Coalesce repeated requests. Move takes priority until acknowledged.
    ******************************************************************************/
   void post(uint32_t action) noexcept
   {
      auto old = pending.load();
      while(old != UNDA22_MOVE && !pending.compare_exchange_weak(old, action))
      {
      }
   }



   /*******************************************************************************
    ** A paused fade may submit the first frame of a scheduled change. Finish
    ** the acknowledgement even when no new audio is being requested.
    ******************************************************************************/
   void acknowledge(uint64_t submitted) noexcept
   {
      if(scheduled_ && submitted > boundary_)
      {
         const auto count = size.load();
         if(count < history.size())
         {
            history[count] = (static_cast<uint32_t>(boundary_ / (2ULL * source_rate)) << 2) | scheduled_;
         }
         if(count <= history.size())
            size.store(count + 1);
         const bool move = scheduled_ == UNDA22_MOVE;
         if(move || (scheduled_ == UNDA22_FLOW && held.load()))
         {
            origin.store(boundary_);
            answering.store(move);
         }
         held.store(scheduled_ == UNDA22_HOLD);
         auto expected = scheduled_;
         pending.compare_exchange_strong(expected, UNDA22_CONTINUE);
         scheduled_ = UNDA22_CONTINUE;
      }
   }



   /*******************************************************************************
    ** A Move lasts exactly eight bars. Report only the submitted interval.
    ******************************************************************************/
   bool in_answer(uint64_t submitted, uint32_t rate) const noexcept
   {
      return !held.load() && answering.load() && submitted - origin.load() < 16ULL * rate;
   }



   /*******************************************************************************
    ** A block crossing the second downbeat would make the next command late.
    ******************************************************************************/
   static bool can_render(uint64_t submitted, uint64_t rendered, uint32_t frames, uint32_t rate) noexcept
   {
      return rendered + frames <= submitted + rate * 2ULL;
   }



   /*******************************************************************************
    ** The producer alone knows how far the immutable audio extends. A change
    ** inside that interval must wait for the next unrendered boundary.
    ******************************************************************************/
   bool advance(uint64_t submitted, unda22_engine* engine, uint64_t rendered) noexcept
   {
      acknowledge(submitted);
      const auto desired = pending.load();
      if(!desired || desired == scheduled_ || (scheduled_ && rendered > boundary_))
      {
         return true;
      }
      if(unda22_direct(engine, desired, &boundary_) != UNDA22_OK)
      {
         return false;
      }
      scheduled_ = desired;
      return true;
   }

   uint32_t source_rate = UNDA22_SAMPLE_RATE;
   std::array<uint32_t, 4096> history{};
   std::atomic<size_t> size{0};
   std::atomic<uint32_t> pending{UNDA22_CONTINUE};
   std::atomic<bool> held{false};
   std::atomic<uint64_t> origin{0};
   std::atomic<bool> answering{false};

 private:
   uint64_t boundary_ = 0;
   uint32_t scheduled_ = UNDA22_CONTINUE;
};
}
#endif
