/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_MOBILE_PLAYBACK_HPP
#define UNDA22_MOBILE_PLAYBACK_HPP

#ifdef MOBILE_TEST_BRIDGE
#   include "TestBridge.hpp"
#else
#   include <UndaApple.h>
#   include <unda22/engine.h>
#endif

#include <algorithm>
#include <array>
#include <atomic>
#include <cstdint>

namespace mobile
{
/*******************************************************************************
 ** Main-thread policy. Only an uninterrupted play request survives a call.
 ******************************************************************************/
struct Transport
{
   bool playing = false;
   bool interrupted = false;
   bool resume = false;



   bool play() noexcept
   {
      playing = !interrupted;
      return playing;
   }



   // Only a local Play may retry activation if the OS never sends Ended.
   // Canceling pending resume remains a separate first tap.
   void retryActivation() noexcept
   {
      if(!resume)
      {
         interrupted = false;
      }
   }



   void pause() noexcept
   {
      playing = false;
      resume = false;
   }



   void begin() noexcept
   {
      if(!interrupted)
      {
         resume = playing;
         interrupted = true;
         playing = false;
      }
   }



   bool end(bool allowed) noexcept
   {
      if(interrupted)
      {
         interrupted = false;
         playing = resume && allowed;
         resume = false;
      }
      return playing;
   }



   bool routeLost(bool disconnected, bool sameOutput) noexcept
   {
      if((playing || interrupted) && (disconnected || !sameOutput))
      {
         pause();
         return true;
      }
      return false;
   }



   bool animate(bool visible, bool enabled, bool reduced) const noexcept
   {
      return visible && enabled && playing && !reduced;
   }
};



/*******************************************************************************
 ** One render owner. Keep the engine alive across audio graph replacements.
 ** Submit both kinds of request to the same owner. Engine revision 3
 ** defers mode changes while holding and retains the latest request.
 ******************************************************************************/
class Source
{
   decltype(ua_create(0, 48000)) engine_;
   std::array<float, 1024> samples_{};
   std::atomic<uint32_t> requests_{0};



   bool drain(uint64_t* applied = nullptr) noexcept
   {
      const auto pending = requests_.load();
      if(!pending)
      {
         return true;
      }
      const auto action = pending & 0xffU;
      const auto mode = pending >> 8;
      uint64_t boundary = 0;
      const bool good = (!mode || ua_direct(engine_, mode, &boundary) == UNDA22_OK)
         && (!action || ua_direct(engine_, action, &boundary) == UNDA22_OK);
      if(good && action == UNDA22_MOVE)
      {
         movingUntil.store(boundary);
      }
      if(good && applied)
      {
         *applied = boundary;
      }
      auto previous = pending;
      for(;;)
      {
         const uint32_t nextAction = action ? 0 : previous & 0xffU;
         const uint32_t nextMode = (previous >> 8) == mode ? 0 : previous & 0xffffff00U;
         if(requests_.compare_exchange_weak(previous, nextAction | nextMode))
         {
            break;
         }
      }
      return good;
   }



 public:
   static_assert(std::atomic<uint64_t>::is_always_lock_free);
   static_assert(std::atomic<uint32_t>::is_always_lock_free);
   std::atomic<uint64_t> frames{0};
   std::atomic<uint64_t> movingUntil{0};
   std::atomic<uint32_t> faults{0};
   std::atomic<uint64_t> cue{0};
   std::atomic<uint32_t> event{0};



   explicit Source(uint64_t seed, uint32_t rate = 48000) noexcept : engine_(ua_create(seed, rate))
   {
   }



   Source(const Source&) = delete;
   Source& operator=(const Source&) = delete;



   ~Source()
   {
      ua_destroy(engine_);
   }



   bool ready() const noexcept
   {
      return engine_ != nullptr;
   }



   bool canDirect() const noexcept
   {
      return (requests_.load() & 0xffU) == 0 && (movingUntil.load() == 0 || frames.load() > movingUntil.load());
   }



   bool direct(uint32_t action) noexcept
   {
      if(!canDirect() || action < UNDA22_HOLD || action > UNDA22_MOVE)
      {
         return false;
      }
      requests_.fetch_or(action);
      return true;
   }



#ifdef UNDA22_MODE_DEEP_FOCUS
   void focus(uint32_t mode) noexcept
   {
      auto pending = requests_.load();
      while(!requests_.compare_exchange_weak(pending, (pending & 0xffU) | (mode << 8)))
      {
      }
   }
#endif



   /*******************************************************************************
    ** Render queue only. Obtain the actual bar even while the graph is paused.
    ******************************************************************************/
   uint64_t submit() noexcept
   {
      uint64_t boundary = 0;
      return drain(&boundary) ? boundary : 0;
   }



   /*******************************************************************************
    ** Convert the interleaved master to two AVAudioSourceNode planes. Render in
    ** bounded chunks so a route with a larger hardware quantum needs no new memory.
    ******************************************************************************/
   bool render(float* left, float* right, uint32_t count) noexcept
   {
      bool good = ready() && drain();
      uint32_t offset = 0;
      while(good && offset < count)
      {
         const auto size = std::min<uint32_t>(count - offset, 512);
         good = ua_render(engine_, samples_.data(), samples_.size(), size) == UNDA22_OK;
         if(good)
         {
            for(size_t index = 0; index < size; ++index)
            {
               left[offset + index] = samples_[2 * index];
               right[offset + index] = samples_[2 * index + 1];
            }
            offset += size;
            frames.fetch_add(size);
         }
      }
      if(!good)
      {
         std::fill_n(left, count, 0.0F);
         std::fill_n(right, count, 0.0F);
         faults.fetch_add(1);
         return false;
      }
      cue.store(ua_cue(engine_));
      event.store(ua_event(engine_));
      return true;
   }
};
}

#endif
