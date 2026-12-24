/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "directions.hpp"
#include "playback.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string_view>

namespace
{
/*******************************************************************************
 ** Exit nonzero even under the Release configuration.
 ******************************************************************************/
void check(bool condition, const char* detail)
{
   if(!condition)
   {
      std::fprintf(stderr, "%s\n", detail);
      std::exit(EXIT_FAILURE);
   }
}



/*******************************************************************************
 ** The optional meter sees only the requested stereo history before playback gain.
 ******************************************************************************/
void metering()
{
   auto history = std::make_unique<unda::MeterHistory>();
   const std::array samples{0.125f, -0.125f, 0.25f, 0.75f};
   std::array<float, 6> result{};
   history->publish(0, samples);
   check(history->read(1, result), "One submitted frame");
   check(result == std::array{0.0f, 0.0f, 0.0f, 0.0f, 0.125f, -0.125f}, "Leaked future music");
   history->publish(unda::Playback::capacity, samples);
   check(!history->read(2, result), "Stale meter frame");
   const uint64_t wrap = (uint64_t{1} << 32) - 1;
   history->publish(wrap, samples);
   std::array<float, 4> wrapped{};
   check(history->read(wrap + 2, wrapped) && wrapped == samples, "Wrapped stereo history");
}



/*******************************************************************************
 ** Preserve sentinels, ramp gain on the audio consumer, keep user gain
 ** outside the master, and retain pending frames on a failed device write.
 ******************************************************************************/
void packets()
{
   auto queue = std::make_unique<unda::Playback>();
   std::array<float, 2048> source;
   std::array<float, 514> output;
   source.fill(0.5f);
   output.fill(-1);
   check(queue->push(source), "Prefill");
   const auto original = source;
   queue->volume(0.5f);
   queue->play();
   const auto first = queue->prepare(output);
   check(first.frames == 257 && output[0] > 0 && output[0] < 0.01f && output.back() == 0.25f, "Start ramp");
   check(queue->position() == 0 && queue->available() == 1024, "Uncommitted samples lost");
   const auto replay = output;
   queue->commit(queue->prepare(output));
   check(output == replay && source == original && queue->position() == 257, "Failed write retry");
   queue->pause();
   queue->commit(queue->prepare(output));
   check(output[0] > 0.23f && output.back() == 0 && queue->position() == 497, "Pause ramp length");
   queue->commit(queue->prepare(output));
   check(queue->position() == 497 && queue->underruns() == 0, "Pause advanced");
   queue->play();
   queue->volume(0);
   for(int i = 0; i < 3; ++i)
   {
      queue->commit(queue->prepare(output));
   }
   check(queue->position() == 1024 && queue->underruns() == 1 && output.back() == 0, "Starvation accounting");
   queue->lost();
   queue->pause();
   check(queue->state() == UNDA22_DEVICE_LOST, "Pause cleared route loss");
   check(queue->push(source), "Refill after loss");
   queue->commit(queue->prepare(output));
   check(queue->position() == 1024, "Loss routed audio");
   queue->play();
   queue->commit(queue->prepare(output));
   check(queue->position() == 1281 && output.back() == 0, "Explicit resume");
}



/*******************************************************************************
 ** Cross many queue wraps with unequal producer and consumer packets.
 ** Detect dropped or duplicated samples and never overwrite unread frames.
 ******************************************************************************/
void wraps()
{
   auto queue = std::make_unique<unda::Playback>();
   std::array<float, 2048> source;
   std::array<float, 514> output;
   queue->play();
   queue->volume(1);
   uint64_t sent = 0;
   for(int turn = 0; turn < 1500; ++turn)
   {
      for(;;)
      {
         for(size_t i = 0; i < source.size(); ++i)
         {
            source[i] = static_cast<float>((sent + i) % 997) / 1024;
         }
         if(!queue->push(source))
         {
            break;
         }
         sent += source.size();
      }
      const auto packet = queue->prepare(output);
      check(packet.frames == 257, "Short packet");
      for(size_t i = 0; i < output.size(); ++i)
      {
         const auto offset = queue->position() * 2 + i;
         if(offset >= 480)
         {
            check(output[i] == static_cast<float>(offset % 997) / 1024, "Ring discontinuity");
         }
      }
      queue->commit(packet);
   }
   check(queue->underruns() == 0, "Lost a packet");
}



/*******************************************************************************
 ** Compare one second of live source packets to a single offline render.
 ** The first 240 frames include the intentional fade from silence.
 ******************************************************************************/
void aligned()
{
   unda22_engine* live = nullptr;
   unda22_engine* offline = nullptr;
   check(unda22_create(UNDA22_ABI_VERSION, &live) == UNDA22_OK && unda22_create(UNDA22_ABI_VERSION, &offline) == UNDA22_OK, "Engine allocation");
   check(unda22_start(live, 22) == UNDA22_OK && unda22_start(offline, 22) == UNDA22_OK, "Start session");
   auto queue = std::make_unique<unda::Playback>();
   auto reference = std::make_unique<std::array<float, 96000>>();
   check(unda22_render(offline, reference->data(), reference->size(), 48000) == UNDA22_OK, "Reference");
   queue->play();
   queue->volume(1);
   std::array<float, 2048> block{};
   std::array<float, 960> output{};
   for(size_t offset = 0; offset < reference->size(); offset += output.size())
   {
      if(queue->available() < 480)
      {
         check(unda22_render(live, block.data(), block.size(), 1024) == UNDA22_OK && queue->push(block), "Live source");
      }
      queue->commit(queue->prepare(output));
      const auto start = offset ? 0u : 480u;
      check(std::ranges::equal(std::span{output}.subspan(start), std::span{*reference}.subspan(offset + start, output.size() - start)), "Sample mismatch");
   }
   unda::EventHistory history;
   for(uint64_t i = 0; i < 80; ++i)
   {
      history.publish(i * 6000 + 1, static_cast<uint32_t>(i + 1));
   }
   check(history.at(0) == 0 && history.at(1) == 0, "Stale visual event");
   check(history.at(76ULL * 6000) == 76 && history.at(76ULL * 6000 + 1) == 77, "Lookahead reached the screen");
   check(!unda::Directions::can_render(95520, 191488, 1024, 48000), "Crossed the next unscheduled bar");
   check(unda::Directions::can_render(96512, 191488, 1024, 48000), "A complete bar fits");
   check(!unda::Directions::can_render(191040, 382976, 2048, 96000), "Crossed the reference-rate bar");
   unda::Directions controls;
   controls.post(UNDA22_HOLD);
   check(!controls.advance(0, nullptr, 0), "Ignored invalid control path");
   check(controls.advance(0, live, 48128), "Hold request");
   for(unsigned i = 47; i < 94; ++i)
   {
      check(unda22_render(live, block.data(), block.size(), 1024) == UNDA22_OK, "Render to first transition");
   }
   check(controls.advance(96000, live, 96256) && !controls.held, "Advanced before submission");
   controls.post(UNDA22_MOVE);
   controls.post(UNDA22_MOVE);
   check(controls.advance(96000, live, 96256) && !controls.held, "Changed committed buffer");
   check(controls.advance(96001, live, 96256) && controls.held && controls.pending == UNDA22_MOVE, "Late move lost");
   for(unsigned i = 94; i < 188; ++i)
   {
      check(unda22_render(live, block.data(), block.size(), 1024) == UNDA22_OK, "Render into reply");
   }
   controls.acknowledge(192001);
   check(!controls.held && !controls.pending, "Paused fade did not acknowledge Move");
   check(controls.in_answer(192001, 48000) && controls.in_answer(959999, 48000) && !controls.in_answer(960000, 48000), "Answer duration");
   check(controls.origin == 192000 && controls.answering, "Missing submitted answer");
   controls.post(UNDA22_FLOW);
   check(controls.advance(192001, live, 192512), "Cancel unused hold");
   check(controls.advance(288001, live, 288768) && controls.origin == 192000 && controls.answering, "Cancellation reset the answer");
   unda22_destroy(&live);
   unda22_destroy(&offline);
}



/*******************************************************************************
 ** Keep two complete minutes for a listening check. The first phrase plays
 ** normally. Five held phrases lead to one answer at 1:36 and flow at 1:52.
 ******************************************************************************/
void hold_take()
{
   check(!std::filesystem::exists("hold.f32"), "Hold take already exists");
   std::ofstream stream("hold.f32", std::ios::binary);
   check(stream.good(), "Use an empty folder for the listening take");
   unda22_engine* engine = nullptr;
   check(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK && unda22_start(engine, 22) == UNDA22_OK, "Start hold take");
   std::array<float, 12000> block{};
   std::array<float, 2> previous{};
   uint64_t boundary = 0;
   for(uint64_t i = 0; i < 960; ++i)
   {
      if(i == 127 || i == 767)
      {
         const bool holding = i == 127;
         check(unda22_direct(engine, holding ? UNDA22_HOLD : UNDA22_MOVE, &boundary) == UNDA22_OK, "Command rejected");
         check(boundary == (holding ? 768000u : 4608000u), "Wrong downbeat");
      }
      check(unda22_render(engine, block.data(), block.size(), 6000) == UNDA22_OK, "Hold render");
      float peak = 0;
      for(size_t sample = 0; sample < block.size(); ++sample)
      {
         auto& last = previous[sample % 2];
         const float value = block[sample];
         check(std::isfinite(value) && std::abs(value - last) < 0.35f, "Discontinuous reply");
         peak = std::max(peak, std::abs(value));
         last = value;
      }
      check(peak > 0.0001f && peak < 0.9f, "Unexpected mute or clipping");
      stream.write(reinterpret_cast<const char*>(block.data()), sizeof(block));
   }
   stream.close();
   check(stream.good(), "Incomplete hold take");
   unda22_destroy(&engine);
}
}



/*******************************************************************************
 ** Exercise the packet path without opening or changing any Windows device.
 ******************************************************************************/
int main(int argc, char** argv)
try
{
   if(argc == 2 && std::string_view(argv[1]) == "--capture")
   {
      hold_take();
   }
   auto starved = std::make_unique<unda::Playback>();
   std::array<float, 32> tail{};
   tail.fill(1);
   check(starved->push(tail), "Short source");
   starved->play();
   starved->commit(starved->prepare(tail));
   starved->pause();
   starved->commit(starved->prepare(tail));
   check(starved->quiet() && tail.front() == 0 && starved->position() == 16, "Pause hung on empty ring");
   auto timed = std::make_unique<unda::Playback>(48000, unda::Playback::Start{48000});
   timed->ending = 48007;
   tail.fill(1);
   check(timed->push(tail), "Timed source");
   timed->play();
   timed->commit(timed->prepare(tail));
   check(timed->quiet() && timed->state() == UNDA22_PAUSED && timed->position() == 48007, "Timed end overran");
   check(timed->underruns() == 0 && timed->available() == 9 && tail.back() == 0, "Timed end starvation");
   timed->ending = 0;
   timed->play();
   timed->commit(timed->prepare(std::span{tail}.first(18)));
   check(timed->position() == 48016 && timed->underruns() == 0, "Continuation lost samples");
   for(const uint32_t rate : {48000u, 96000u})
   {
      auto late = std::make_unique<unda::Playback>(rate);
      std::array<float, 4096> audio{};
      audio.fill(1.0f);
      check(late->push(audio), "Buffered ending");
      late->ending = 1025;
      late->play();
      auto block = std::span{audio}.first(2048);
      const auto tentative = late->prepare(block);
      const auto final_level = block.back();
      check(final_level > 0 && late->position() == 0, "Preparation consumed music");
      late->commit(late->prepare(block));
      check(block.back() == final_level && tentative.frames == 1024, "Retry changed ending");
      late->ending = 0;
      late->commit(late->prepare(block));
      check(block.front() >= final_level && block.back() > block.front(), "Late extension dipped");
      check(late->position() == 2048 && late->underruns() == 0 && late->state() == UNDA22_PLAYING, "Late extension stopped");
   }
   metering();
   aligned();
   packets();
   wraps();
   std::puts("Playback queue passed");
}
catch(const std::exception& error)
{
   std::fprintf(stderr, "%s\n", error.what());
   return EXIT_FAILURE;
}
