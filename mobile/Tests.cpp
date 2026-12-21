/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef MOBILE_SHARED_BRIDGE
#   define MOBILE_TEST_BRIDGE
#endif
#include "Buffer.hpp"
#include "Layout.hpp"

#include <cassert>


int main()
{
   assert(!mobile::layout(false, 390, 780, false).split);
   assert(mobile::layout(false, 700, 340, false).split);
   assert(!mobile::layout(true, 700, 340, false).split);
   assert(mobile::layout(true, 1024, 768, false).split);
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

   mobile::Source source(22);
   auto* reference = ua_create(22, 48000);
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
      assert(source.event.load() == ua_event(reference));
   };
   compare();
   assert(source.frames.load() == count);
   assert(!source.direct(0));
   assert(source.direct(UNDA22_HOLD));
   assert(!source.direct(UNDA22_MOVE));
   uint64_t boundary = 0;
   assert(ua_direct(reference, UNDA22_HOLD, &boundary) == UNDA22_OK);
#ifdef UNDA22_MODE_DEEP_FOCUS
   source.focus(UNDA22_MODE_FLOW);
   source.focus(UNDA22_MODE_DEEP_FOCUS);
#endif
   while(source.frames.load() <= boundary)
   {
      compare();
   }
   assert(source.direct(UNDA22_MOVE));
#ifdef UNDA22_MODE_DEEP_FOCUS
   assert(ua_direct(reference, UNDA22_MODE_DEEP_FOCUS, &boundary) == UNDA22_OK);
#endif
   assert(ua_direct(reference, UNDA22_MOVE, &boundary) == UNDA22_OK);
   compare();
   assert(!source.canDirect());
   while(source.frames.load() <= boundary + count)
   {
      compare();
   }
   assert(source.canDirect());
   assert(source.faults.load() == 0);
   ua_destroy(reference);

   mobile::Buffer buffer;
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
      assert(a == left && b == right);
      assert(buffer.consumed() == static_cast<uint64_t>(index + 1) * count);
   }
   assert(buffer.underruns.load() == 1);
}
