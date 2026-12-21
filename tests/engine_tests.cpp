/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/engine.h>

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>

namespace
{

/*******************************************************************************
 ** Keep contract checks active in release builds where assert is disabled.
 ******************************************************************************/
void check(bool passed, const char* expression, int line)
{
   if(!passed)
   {
      std::printf("{\"test\":\"engine.contract\",\"line\":%d,\"condition\":\"%s\"}\n", line, expression);
      std::exit(EXIT_FAILURE);
   }
}
#define CHECK(condition) check((condition), #condition, __LINE__)



/*******************************************************************************
 ** A mid-bar request leaves the rendered prefix untouched. Compare the
 ** same downbeats and bass with and without focus at both source rates.
 ******************************************************************************/
void switch_focus(uint32_t rate)
{
   unda22_engine* flow = nullptr;
   unda22_engine* take = nullptr;
   CHECK(unda22_create(UNDA22_ABI_VERSION, &flow) == UNDA22_OK);
   CHECK(unda22_create(UNDA22_ABI_VERSION, &take) == UNDA22_OK);
   CHECK(unda22_start_rate(flow, 22, {rate}) == UNDA22_OK);
   CHECK(unda22_start_rate(take, 22, {rate}) == UNDA22_OK);
   std::array<float, 24000> reference{};
   std::array<float, 24000> switched{};
   double power = 0;
   double baseline = 0;
   double change = 0;
   const auto frames = rate / 8;
   for(unsigned tick = 0; tick < 64; ++tick)
   {
      if(tick == 7 || tick == 39)
      {
         uint64_t boundary = 0;
         CHECK(unda22_direct(take, tick == 7 ? UNDA22_MODE_DEEP_FOCUS : UNDA22_MODE_FLOW, &boundary) == UNDA22_OK);
         CHECK(boundary == (tick == 7 ? 2ULL : 6ULL) * rate);
      }
      CHECK(unda22_render(flow, reference.data(), reference.size(), frames) == UNDA22_OK);
      CHECK(unda22_render(take, switched.data(), switched.size(), frames) == UNDA22_OK);
      CHECK(unda22_event(flow) == unda22_event(take));
      if(tick < 16)
      {
         CHECK(reference == switched);
      }
      else if(tick < 48)
      {
         for(unsigned i = 0; i < frames * 2; ++i)
         {
            power += switched[i] * switched[i];
            baseline += reference[i] * reference[i];
            change += (reference[i] - switched[i]) * (reference[i] - switched[i]);
         }
      }
   }
   CHECK(change > 0.00001 * baseline);
   CHECK(power > 0.8 * baseline && power < 1.2 * baseline);
   CHECK(unda22_destroy(&flow) == UNDA22_OK);
   CHECK(unda22_destroy(&take) == UNDA22_OK);
}



/*******************************************************************************
 ** Compare the two actual clocks at every sixteenth, including a queued hold.
 ** A second high-rate pass uses uneven packets to check reset and determinism.
 ******************************************************************************/
void reference_rate()
{
   unda22_engine* normal = nullptr;
   unda22_engine* high = nullptr;
   CHECK(unda22_create(UNDA22_ABI_VERSION, &normal) == UNDA22_OK);
   CHECK(unda22_create(UNDA22_ABI_VERSION, &high) == UNDA22_OK);
   CHECK(unda22_start_rate(nullptr, 22, {96000}) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_start_rate(high, 22, {44100}) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_cue(nullptr) == 0);
   CHECK(unda22_cue(normal) == 0);
   CHECK(unda22_start(normal, 22) == UNDA22_OK);
   CHECK(unda22_start_rate(high, 22, {96000}) == UNDA22_OK);
   std::array<float, 12000> low{};
   std::array<float, 24000> full{};
   std::array<float, 24000> start{};
   double energy = 0;
   double standard = 0;
   double difference = 0;
   for(int tick = 0; tick < 132; ++tick)
   {
      CHECK(unda22_render(normal, low.data(), low.size(), 6000) == UNDA22_OK);
      CHECK(unda22_render(high, full.data(), full.size(), 12000) == UNDA22_OK);
      CHECK(unda22_event(normal) == unda22_event(high));
      CHECK(unda22_cue(normal) == unda22_cue(high));
      if(tick < 16)
      {
         CHECK(unda22_cue(normal) == 0x20195a5720175a23ULL);
      }
      else
      {
         // One echo and the last three bars of the interrupted passage.
         CHECK(unda22_cue(normal) == (tick < 80 ? 0 : 0x20157a2320159a57ULL));
      }
      if(tick == 0)
      {
         start = full;
         uint64_t a = 0;
         uint64_t b = 0;
         CHECK(unda22_direct(normal, UNDA22_HOLD, &a) == UNDA22_OK);
         CHECK(unda22_direct(high, UNDA22_HOLD, &b) == UNDA22_OK);
         CHECK(a == 96000 && b == 192000);
      }
      for(size_t i = 0; i < full.size(); ++i)
      {
         const double sample = full[i];
         CHECK(std::isfinite(sample) && std::abs(sample) < 0.90);
         CHECK(i < 2 || std::abs(sample - full[i - 2]) < 0.35);
         energy += sample * sample;
         if(i % 4 < 2)
         {
            const double other = low[i / 4 * 2 + i % 2];
            standard += other * other;
            difference += (other - sample) * (other - sample);
         }
      }
   }
   CHECK(standard > 1 && energy / standard > 1.6 && energy / standard < 2.4);
   CHECK(difference > 0.00001 && difference < 0.18 * standard);
   CHECK(unda22_reset(high) == UNDA22_OK);
   CHECK(unda22_render(high, full.data(), full.size(), 511) == UNDA22_OK);
   CHECK(unda22_render(high, full.data() + 1022, full.size() - 1022, 11489) == UNDA22_OK);
   CHECK(full == start);
   CHECK(unda22_cue(high) == 0x20195a5720175a23ULL);
   CHECK(unda22_destroy(&normal) == UNDA22_OK);
   CHECK(unda22_destroy(&high) == UNDA22_OK);
}



/*******************************************************************************
 ** Compare actual stereo samples from the same take. Commands midway through
 ** a bar must preserve its tail, then diverge audibly within the next beat.
 ******************************************************************************/
void audible_directions(uint32_t rate, uint64_t seed)
{
   std::array<unda22_engine*, 3> takes{};
   constexpr std::array actions{UNDA22_CONTINUE, UNDA22_HOLD, UNDA22_MOVE};
   std::array<std::array<float, 2048>, 3> samples{};
   std::array<double, 3> power{};
   std::array<double, 3> difference{};
   std::array<std::array<float, 2>, 3> previous{};
   const uint32_t boundary = 2 * rate;
   for(auto& engine : takes)
   {
      CHECK(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK);
      CHECK(unda22_start_rate(engine, seed, {rate}) == UNDA22_OK);
   }
   for(uint32_t frame = 0; frame < boundary + rate / 2;)
   {
      const auto end = frame < rate ? rate : (frame < boundary ? boundary : boundary + rate / 2);
      const auto count = std::min(1024u, end - frame);
      for(size_t i = 0; i < takes.size(); ++i)
      {
         if(frame == rate && i)
         {
            uint64_t scheduled = 0;
            CHECK(unda22_direct(takes[i], actions[i], &scheduled) == UNDA22_OK && scheduled == boundary);
         }
         CHECK(unda22_render(takes[i], samples[i].data(), samples[i].size(), count) == UNDA22_OK);
      }
      for(size_t sample = 0; sample < 2ULL * count; ++sample)
      {
         for(size_t i = 0; i < takes.size(); ++i)
         {
            const double value = samples[i][sample];
            auto& last = previous[i][sample % 2];
            CHECK(std::isfinite(value) && std::abs(value) < 0.9 && std::abs(value - last) < 0.35);
            last = static_cast<float>(value);
            const double delta = value - samples[(i + 1) % takes.size()][sample];
            if(frame < boundary)
            {
               CHECK(delta == 0);
            }
            else
            {
               power[i] += value * value;
               difference[i] += delta * delta;
            }
         }
      }
      frame += count;
   }
   for(size_t i = 0; i < takes.size(); ++i)
   {
      CHECK(power[i] > 0.5 * power[0] && power[i] < 2 * power[0]);
      CHECK(difference[i] > 0.01 * power[0]);
      CHECK(unda22_destroy(&takes[i]) == UNDA22_OK);
   }
}



/*******************************************************************************
 ** An invalid call must preserve every caller buffer and the live handle.
 ******************************************************************************/
void lifetime_and_errors()
{
   unda22_engine* engine = nullptr;
   CHECK(unda22_create(UNDA22_ABI_VERSION, nullptr) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_create(0, &engine) == UNDA22_INCOMPATIBLE_ABI);
   CHECK(unda22_create(1, &engine) == UNDA22_INCOMPATIBLE_ABI && !engine);
   CHECK(unda22_create(2, &engine) == UNDA22_INCOMPATIBLE_ABI && !engine);
   CHECK(engine == nullptr);
   CHECK(unda22_reset(nullptr) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_start(nullptr, 22) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_destroy(nullptr) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_render(nullptr, nullptr, 0, 0) == UNDA22_INVALID_ARGUMENT);

   CHECK(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK);
   const auto original = engine;
   CHECK(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_INVALID_ARGUMENT);
   CHECK(engine == original);
   CHECK(unda22_render(engine, nullptr, 0, 0) == UNDA22_OK);
   CHECK(unda22_render(engine, nullptr, 2, 1) == UNDA22_INVALID_ARGUMENT);

   std::array<float, 6> guard{1, 2, 3, 4, 5, 6};
   const auto untouched = guard;
   CHECK(unda22_render(engine, guard.data(), 5, 3) == UNDA22_BUFFER_TOO_SMALL);
   CHECK(unda22_render(engine, guard.data(), guard.size(), UINT32_MAX) == UNDA22_BUFFER_TOO_SMALL);
   CHECK(guard == untouched);
   CHECK(unda22_render(engine, guard.data() + 1, 4, 2) == UNDA22_OK);
   CHECK(guard.front() == 1 && guard.back() == 6);
   CHECK(guard[1] == 0 && guard[2] == 0);
   CHECK(guard[3] > 0 && guard[4] > guard[3]);
   CHECK(unda22_destroy(&engine) == UNDA22_OK);
   CHECK(engine == nullptr);
   CHECK(unda22_destroy(&engine) == UNDA22_OK);
   CHECK(unda22_reset(engine) == UNDA22_INVALID_ARGUMENT);
}



/*******************************************************************************
 ** Split a render across two handles and the one-second probe wrap. Resetting
 ** one handle must leave the other intact. At 50 ms the two channels cross
 ** zero in opposite directions after 11 and 16.5 cycles respectively.
 ******************************************************************************/
void continuous_and_independent()
{
   constexpr uint32_t frames = UNDA22_SAMPLE_RATE + 17;
   constexpr size_t channel_count = UNDA22_CHANNELS;
   static std::array<float, frames * channel_count> full;
   static std::array<float, frames * channel_count> split;
   full.fill(1.0f);
   split.fill(-1.0f);
   unda22_engine* reference_engine = nullptr;
   unda22_engine* streaming_engine = nullptr;
   CHECK(unda22_create(UNDA22_ABI_VERSION, &reference_engine) == UNDA22_OK);
   CHECK(unda22_create(UNDA22_ABI_VERSION, &streaming_engine) == UNDA22_OK);
   CHECK(reference_engine != streaming_engine);
   CHECK(unda22_render(reference_engine, full.data(), full.size(), frames) == UNDA22_OK);
   CHECK(unda22_render(streaming_engine, split.data(), split.size(), 1) == UNDA22_OK);
   CHECK(unda22_reset(reference_engine) == UNDA22_OK);
   CHECK(unda22_destroy(&reference_engine) == UNDA22_OK);
   CHECK(unda22_render(streaming_engine, nullptr, 0, 0) == UNDA22_OK);
   CHECK(unda22_render(streaming_engine, split.data(), 1, 1) == UNDA22_BUFFER_TOO_SMALL);
   size_t offset = UNDA22_CHANNELS;

   constexpr uint32_t middle = UNDA22_SAMPLE_RATE - 1 - (1 + 255 + 1024);
   for(uint32_t count : {255u, 1024u, middle, 18u})
   {
      CHECK(unda22_render(streaming_engine, split.data() + offset, split.size() - offset, count) == UNDA22_OK);
      offset += count * channel_count;
   }
   CHECK(offset == full.size());
   CHECK(full == split);
   CHECK(unda22_destroy(&streaming_engine) == UNDA22_OK);

   for(float sample : full)
   {
      CHECK(std::isfinite(sample) && std::abs(sample) <= 0.0625f);
   }

   constexpr auto crossing = (UNDA22_SAMPLE_RATE / 20) * channel_count;
   CHECK(full[crossing - 2] < 0 && full[crossing + 2] > 0);
   CHECK(full[crossing - 1] > 0 && full[crossing + 3] < 0);
   CHECK(full[UNDA22_SAMPLE_RATE * channel_count] == 0);
   CHECK(full[UNDA22_SAMPLE_RATE * channel_count + 3] == full[3]);
}



/*******************************************************************************
 ** Require identical samples across the first phrase, resets and packet sizes.
 ******************************************************************************/
void play_music()
{
   constexpr uint32_t frames = 768019;
   static std::array<float, frames * 2ULL> full;
   static std::array<float, frames * 2ULL> split;
   unda22_engine* engine = nullptr;
   CHECK(unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK);
   CHECK(unda22_event(nullptr) == 0 && unda22_event(engine) == 0);
   uint64_t boundary = 0;
   CHECK(unda22_direct(nullptr, UNDA22_HOLD, &boundary) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_direct(engine, UNDA22_HOLD, &boundary) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_start(engine, 22) == UNDA22_OK);
   CHECK(unda22_direct(engine, 97, &boundary) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_direct(engine, UNDA22_HOLD, nullptr) == UNDA22_INVALID_ARGUMENT);
   CHECK(unda22_direct(engine, UNDA22_HOLD, &boundary) == UNDA22_OK && boundary == 96000);
   CHECK(unda22_direct(engine, UNDA22_FLOW, &boundary) == UNDA22_OK && boundary == 96000);
   CHECK(unda22_render(engine, full.data(), full.size(), frames) == UNDA22_OK);
   CHECK(unda22_event(engine) != 0);
   CHECK(unda22_reset(engine) == UNDA22_OK);
   for(uint32_t offset = 0; offset < frames;)
   {
      const auto count = std::min(257u, frames - offset);
      CHECK(unda22_render(engine, split.data() + 2ULL * offset, 2ULL * count, count) == UNDA22_OK);
      offset += count;
   }
   CHECK(full == split);
   CHECK(unda22_direct(engine, UNDA22_MOVE, &boundary) == UNDA22_OK && boundary == 864000);
   float peak = 0;
   for(auto sample : full)
   {
      CHECK(std::isfinite(sample));
      peak = std::max(peak, std::abs(sample));
   }
   CHECK(peak > 0.25f && peak < 0.80f);
   CHECK(unda22_start(engine, 23) == UNDA22_OK);
   CHECK(unda22_render(engine, split.data(), split.size(), frames) == UNDA22_OK);
   CHECK(full != split);
   for(const auto seed : {0ULL, 22ULL, 23ULL, UINT64_MAX})
   {
      CHECK(unda22_start(engine, seed) == UNDA22_OK);
      CHECK(unda22_render(engine, full.data(), full.size(), frames) == UNDA22_OK);
      CHECK(unda22_reset(engine) == UNDA22_OK);
      uint32_t offset = 0;
      bool audible = false;
      while(offset < frames)
      {
         const auto count = std::min(offset % 2 == 0 ? 511u : 2401u, frames - offset);
         CHECK(unda22_render(engine, split.data() + 2ULL * offset, 2ULL * count, count) == UNDA22_OK);
         offset += count;
      }
      CHECK(full == split);
      for(size_t i = 0; i < full.size(); ++i)
      {
         CHECK(std::isfinite(full[i]) && std::abs(full[i]) < 0.90f);
         CHECK(i < 2 || std::abs(full[i] - full[i - 2]) < 0.35f);
         audible = audible || std::abs(full[i]) > 0.25f;
         if((i + 1) % 48000 == 0)
         {
            CHECK(audible);
            audible = false;
         }
      }
   }
   CHECK(unda22_destroy(&engine) == UNDA22_OK);
}
}



/*******************************************************************************
 ** Exercise the DLL independently of the CLI and any audio device.
 ******************************************************************************/
int main()
{
   audible_directions(48000, 22);
   audible_directions(96000, 712);
   switch_focus(48000);
   switch_focus(96000);
   reference_rate();
   lifetime_and_errors();
   continuous_and_independent();
   play_music();
   std::puts("{\"test\":\"engine.contract\",\"passed\":true}");
}
