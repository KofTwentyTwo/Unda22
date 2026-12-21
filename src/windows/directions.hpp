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
 ** Directions and listening modes can share a downbeat without replacing
 ** each other. Only the producer touches scheduled audio and its boundary.
 ******************************************************************************/
struct Transition
{
   std::atomic<uint32_t> pending{UNDA22_CONTINUE};
   uint32_t scheduled = UNDA22_CONTINUE;
   uint64_t boundary = 0;



   /*******************************************************************************
    ** Replace a request only while its downbeat is still unwritten.
    ******************************************************************************/
   bool advance(unda22_engine* engine, uint64_t rendered) noexcept
   {
      const auto desired = pending.load();
      if(!desired || desired == scheduled || (scheduled && rendered > boundary))
      {
         return true;
      }
      if(unda22_direct(engine, desired, &boundary) != UNDA22_OK)
      {
         return false;
      }
      scheduled = desired;
      return true;
   }



   /*******************************************************************************
    ** Retire only the delivered request. A newer choice survives the handoff.
    ******************************************************************************/
   void complete() noexcept
   {
      auto expected = scheduled;
      pending.compare_exchange_strong(expected, UNDA22_CONTINUE);
      scheduled = UNDA22_CONTINUE;
   }
};



/*******************************************************************************
 ** Report each transition when its first frame passes to the consumer.
 ******************************************************************************/
class Directions
{
 public:
   /*******************************************************************************
    ** Coalesce repeated requests. Move takes priority until acknowledged.
    ******************************************************************************/
   void post(uint32_t action) noexcept
   {
      if(action >= UNDA22_MODE_FLOW)
      {
         focus.pending.store(action);
         return;
      }
      auto old = phrase.pending.load();
      while(old != UNDA22_MOVE && !phrase.pending.compare_exchange_weak(old, action))
      {
      }
   }



   /*******************************************************************************
    ** A paused fade may submit the first frame of a scheduled change. Finish
    ** the acknowledgement even when no new audio is being requested.
    ******************************************************************************/
   void acknowledge(uint64_t submitted) noexcept
   {
      if(focus.scheduled && submitted > focus.boundary)
      {
         mode.store(focus.scheduled);
         focus.complete();
         buffered_mode_.store(UNDA22_CONTINUE);
      }
      if(phrase.scheduled && submitted > phrase.boundary)
      {
         const bool move = phrase.scheduled == UNDA22_MOVE;
         if(move || (phrase.scheduled == UNDA22_FLOW && held.load()))
         {
            origin.store(phrase.boundary);
            answering.store(move);
         }
         held.store(phrase.scheduled == UNDA22_HOLD);
         phrase.complete();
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
      if(!phrase.advance(engine, rendered))
      {
         return false;
      }
      // A hold can replace a release until the first sample has been written.
      // The engine retains the requested mode but defers its downbeat too.
      if(phrase.scheduled == UNDA22_HOLD || (held.load() && !phrase.scheduled))
      {
         if(rendered <= focus.boundary)
         {
            focus.scheduled = UNDA22_CONTINUE;
         }
         return true;
      }
      return focus.advance(engine, rendered);
   }

   /*******************************************************************************
    ** Once rendered, a mode is audible next even if the listener reverses it.
    ******************************************************************************/
   void rendered_to(uint64_t rendered) noexcept
   {
      if(focus.scheduled && rendered > focus.boundary)
      {
         buffered_mode_.store(focus.scheduled);
      }
   }



   /*******************************************************************************
    ** Hide a cancelled request while paused. A buffered intermediate mode
    ** takes precedence until the first frame reaches the output.
    ******************************************************************************/
   uint32_t next_mode(uint32_t current) const noexcept
   {
      const auto buffered = buffered_mode_.load();
      const auto target = buffered && buffered != current ? buffered : focus.pending.load();
      return target == current ? UNDA22_CONTINUE : target;
   }

   Transition phrase;
   Transition focus;
   std::atomic<uint32_t> mode{UNDA22_MODE_FLOW};
   std::atomic<bool> held{false};
   std::atomic<uint64_t> origin{0};
   std::atomic<bool> answering{false};

 private:
   std::atomic<uint32_t> buffered_mode_{UNDA22_CONTINUE};
};
}
#endif
