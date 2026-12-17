/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_DIRECTIONS_HPP
#define UNDA22_DIRECTIONS_HPP

#include <unda22/engine.h>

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
    ** The producer alone knows how far the immutable audio extends. A change
    ** inside that interval must wait for the next unrendered boundary.
    ******************************************************************************/
   bool advance(uint64_t submitted, unda22_engine* engine, uint64_t rendered) noexcept
   {
      if(scheduled_ && submitted > boundary_)
      {
         held.store(scheduled_ == UNDA22_HOLD);
         auto expected = scheduled_;
         pending.compare_exchange_strong(expected, UNDA22_CONTINUE);
         scheduled_ = UNDA22_CONTINUE;
      }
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

   std::atomic<uint32_t> pending{UNDA22_CONTINUE};
   std::atomic<bool> held{false};

 private:
   uint64_t boundary_ = 0;
   uint32_t scheduled_ = UNDA22_CONTINUE;
};
}
#endif
