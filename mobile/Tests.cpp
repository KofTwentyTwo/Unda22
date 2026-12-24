/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

// Assertions drive the test actions, including in the Release preset.
#ifdef NDEBUG
#   undef NDEBUG
#endif

#ifndef MOBILE_SHARED_BRIDGE
#   define MOBILE_TEST_BRIDGE
#endif
#include "Buffer.hpp"
#include "Layout.hpp"

#include <cassert>
#include <cmath>
#include <memory>


/*******************************************************************************
 ** Match the direct engine through a hold, a revised mode and the next bar.
 ******************************************************************************/
static void check_focus(uint32_t rate, uint32_t mode, uint32_t exitAction)
{
   mobile::Source source(22, rate);
   auto* reference = ua_create(22, rate);
   assert(source.ready() && reference);
   constexpr uint32_t count = 1027;
   std::array<float, count> left{};
   std::array<float, count> right{};
   std::array<float, static_cast<size_t>(count) * 2> master{};
   const auto compare = [&]()
   {
      assert(source.render(left.data(), right.data(), count));
      assert(ua_render(reference, master.data(), master.size(), count) == UNDA22_OK);
      for(size_t index = 0; index < count; ++index)
      {
         assert(left[index] == master[index * 2]);
         assert(right[index] == master[index * 2 + 1]);
      }
      assert(source.cue.load() == ua_cue(reference));
      assert(source.event.load() == ua_event(reference));
   };
   compare();
   assert(source.frames.load() == count);
   assert(!source.direct(0));
   assert(source.direct(UNDA22_HOLD));
   assert(!source.direct(UNDA22_MOVE));
   uint64_t boundary = 0;
   assert(ua_direct(reference, UNDA22_HOLD, &boundary) == UNDA22_OK);
   source.focus(UNDA22_MODE_FLOW);
   source.focus(UNDA22_MODE_DEEP_FOCUS);
   source.focus(mode);
   while(source.frames.load() <= boundary)
   {
      compare();
   }
   assert(source.direct(exitAction));
   assert(ua_direct(reference, mode, &boundary) == UNDA22_OK);
   assert(ua_direct(reference, exitAction, &boundary) == UNDA22_OK);
   compare();
   assert(source.canDirect() == (exitAction != UNDA22_MOVE));
   while(source.frames.load() <= boundary + rate * 2)
   {
      compare();
   }
   assert(source.canDirect());
   assert(source.faults.load() == 0);
   ua_destroy(reference);
}


int main()
{
   assert(!mobile::layout(false, 390, 780, false).split);
   assert(mobile::layout(false, 700, 340, false).split);
   assert(!mobile::layout(true, 700, 340, false).split);
   assert(mobile::layout(true, 1024, 768, false).split);
   const auto tallPhone = mobile::layout(false, 440, 860, false);
   const auto largeType = mobile::layout(false, 440, 860, true);
   assert(!tallPhone.split && tallPhone.stageWidth == 400);
   assert(tallPhone.stageHeight > 290 && tallPhone.stageHeight <= 300);
   assert(largeType.stageHeight < 230);
   assert(mobile::layout(false, 390, 780, false).stageHeight < 200);
   const auto portrait = mobile::layout(true, 1024, 1366, false);
   assert(!portrait.split && portrait.stageWidth <= 760);
   assert(portrait.stageHeight <= portrait.stageWidth * 0.65);
   for(bool tablet : {false, true})
   {
      for(bool large : {false, true})
      {
         for(int width = 300; width <= 1600; ++width)
         {
            for(int height : {280, 390, 460, 640, 820, 1366})
            {
               const auto view = mobile::layout(tablet, width, height, large);
               assert(view.stageHeight >= 160 && view.stageWidth >= 260);
               assert(!large || (!view.row && !view.split));
               if(view.split)
               {
                  assert(width - 64 - view.stageWidth >= (tablet ? 340 : 300));
               }
            }
         }
      }
   }

   mobile::Transport transport;
   transport.begin();
   assert(!transport.play());
   transport.retryActivation();
   assert(transport.play());
   transport.begin();
   transport.retryActivation();
   assert(!transport.play() && transport.resume);
   transport.pause();
   transport.retryActivation();
   assert(transport.play());
   transport.pause();
   assert(!transport.end(true));
   assert(transport.play());
   assert(transport.animate(true, true, false));
   assert(!transport.animate(false, true, false));
   assert(!transport.animate(true, false, false));
   assert(!transport.animate(true, true, true));
   transport.begin();
   transport.begin();
   assert(!transport.play());
   assert(transport.end(true));
   transport.begin();
   assert(!transport.end(false));
   assert(!transport.end(true));
   assert(transport.play());
   transport.begin();
   transport.pause();
   assert(!transport.end(true));
   assert(!transport.animate(true, true, false));

   assert(transport.play());
   assert(!transport.routeLost(false, true));
   assert(transport.routeLost(false, false));
   assert(!transport.playing);
   assert(transport.play());
   transport.begin();
   assert(transport.routeLost(true, true));
   assert(!transport.end(true));
   assert(!transport.routeLost(true, false));

#ifdef MOBILE_SHARED_BRIDGE
   assert(ua_supports(UNDA22_MODE_FLOW));
   assert(ua_supports(UNDA22_MODE_DEEP_FOCUS));
   assert(ua_supports(UNDA22_MODE_LESS_MELODY));
   assert(!ua_supports(7));
#endif
   for(const auto rate : {48000U, 96000U})
   {
      for(const auto mode : {UNDA22_MODE_FLOW, UNDA22_MODE_DEEP_FOCUS, UNDA22_MODE_LESS_MELODY})
      {
         check_focus(rate, mode, UNDA22_MOVE);
         check_focus(rate, mode, UNDA22_FLOW);
      }
   }

   constexpr uint32_t count = 1027;
   std::array<float, count> left{};
   std::array<float, count> right{};
   // An idle render worker can accept a replacement before Play.
   mobile::Source paused(22);
   assert(paused.direct(UNDA22_HOLD));
   assert(paused.submit() == 96000);
   assert(paused.direct(UNDA22_FLOW));
   assert(paused.submit() == 96000);
   assert(paused.direct(UNDA22_MOVE));
   assert(paused.submit() == 96000);
   assert(!paused.canDirect());

   for(const auto rate : {48000U, 96000U})
   {
      auto queue = std::make_unique<mobile::Buffer>(rate);
      mobile::Source source(22, rate);
      const auto depth = rate == 96000 ? 16384U : 8192U;
      queue->gain.store(1);
      queue->metering.store(true);
      assert(queue->fill(source));
      std::array<float, 1024> captured{};
      assert(!queue->snapshot(captured.data(), 512));
      for(uint32_t offset = 0; offset < depth; offset += 512)
      {
         if(offset == 512)
         {
            queue->gain.store(0);
         }
         assert(queue->consume({left.data(), right.data()}, 512));
         assert(queue->snapshot(captured.data(), 512));
         for(uint32_t i = 0; i < 512; ++i)
         {
            const auto ramp = std::min(1.0F, static_cast<float>(i + 1) / static_cast<float>(rate / 200));
            const auto gain = offset == 0 ? ramp : (offset == 512 ? 1.0F - ramp : 0.0F);
            assert(std::abs(left[i] - captured[i * 2] * gain) < 0.00001F);
            assert(std::abs(right[i] - captured[i * 2 + 1] * gain) < 0.00001F);
         }
      }
      assert(queue->underruns.load() == 0 && queue->consumed() == depth);
      assert(!queue->consume({left.data(), right.data()}, 1));
   }
   mobile::Buffer buffer(48000);
   buffer.gain.store(1);
   mobile::Source stream(22);
   mobile::Source expected(22);
   assert(!buffer.consume({left.data(), right.data()}, count));
   assert(buffer.underruns.load() == 1 && left.back() == 0 && right.front() == 0);
   for(int index = 0; index < 20; ++index)
   {
      assert(buffer.fill(stream));
      assert(buffer.consume({left.data(), right.data()}, count));
      std::array<float, count> a{};
      std::array<float, count> b{};
      assert(expected.render(a.data(), b.data(), count));
      const auto skip = index == 0 ? 240 : 0;
      assert(std::equal(a.begin() + skip, a.end(), left.begin() + skip));
      assert(std::equal(b.begin() + skip, b.end(), right.begin() + skip));
      assert(buffer.consumed() == static_cast<uint64_t>(index + 1) * count);
   }
   assert(buffer.underruns.load() == 1);
}
