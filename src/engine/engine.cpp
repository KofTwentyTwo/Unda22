/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/engine.h>

#include "performance.hpp"

#include <cmath>
#include <new>
#include <numbers>
#include <optional>

namespace
{
constexpr double radians_per_hz = 2.0 * std::numbers::pi / UNDA22_SAMPLE_RATE;



/*******************************************************************************
 ** Distinct pitches expose swapped or incorrectly interleaved channels.
 ******************************************************************************/
float probe(uint32_t position, double frequency_hz) noexcept
{
   return static_cast<float>(0.0625 * std::sin(radians_per_hz * frequency_hz * position));
}
}



/*******************************************************************************
 ** The diagnostic wraps its phase each second. The session clock never resets
 ** at a block, bar or oscillator boundary.
 ******************************************************************************/
struct unda22_engine
{
   bool started = false;
   uint64_t probe_frame = 0;
   uint64_t seed = 0;
   std::optional<unda::Performance<1>> music;
   std::optional<unda::Performance<2>> reference;
};



extern "C"
{
/*******************************************************************************
 ** Keep discovery independent of allocation and device availability.
 ******************************************************************************/
uint32_t unda22_abi_version(void)
{
   return UNDA22_ABI_VERSION;
}



/*******************************************************************************
 ** Diagnostics have no musical event. No device or graphics code crosses the ABI.
 ******************************************************************************/
uint32_t unda22_event(const unda22_engine* engine)
{
   if(engine && engine->reference)
   {
      return engine->reference->event();
   }
   return engine && engine->music ? engine->music->event() : 0;
}



/*******************************************************************************
 ** Expose only the rendered score. No composition work crosses to the UI.
 ******************************************************************************/
uint64_t unda22_cue(const unda22_engine* engine)
{
   if(engine && engine->reference)
   {
      return engine->reference->cue();
   }
   return engine && engine->music ? engine->music->cue() : 0;
}



/*******************************************************************************
 ** Reject incompatible clients before allocating. A live slot is never overwritten.
 ******************************************************************************/
unda22_status unda22_create(uint32_t abi_version, unda22_engine** destination)
{
   if(!destination || *destination)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(abi_version != UNDA22_ABI_VERSION)
   {
      return UNDA22_INCOMPATIBLE_ABI;
   }
   *destination = new(std::nothrow) unda22_engine{};
   return *destination ? UNDA22_OK : UNDA22_OUT_OF_MEMORY;
}



/*******************************************************************************
 ** Construct the score and delay buffers directly inside the owned allocation.
 ******************************************************************************/
unda22_status unda22_start(unda22_engine* engine, uint64_t seed)
{
   return unda22_start_rate(engine, seed, {UNDA22_SAMPLE_RATE});
}



/*******************************************************************************
 ** Choose one complete rendering graph before processing the first sample.
 ******************************************************************************/
unda22_status unda22_start_rate(unda22_engine* engine, uint64_t seed, unda22_rate rate)
{
   const uint32_t hz = rate.hz;
   if(!engine || (hz != UNDA22_SAMPLE_RATE && hz != UNDA22_REFERENCE_RATE))
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   engine->started = false;
   engine->seed = seed;
   if(hz == UNDA22_REFERENCE_RATE)
   {
      engine->music.reset();
      engine->reference.emplace(seed);
   }
   else
   {
      engine->reference.reset();
      engine->music.emplace(seed);
   }
   return UNDA22_OK;
}



/*******************************************************************************
 ** Keep diagnostic probes and invalid commands out of the musical plan.
 ******************************************************************************/
unda22_status unda22_direct(unda22_engine* engine, uint32_t action, uint64_t* boundary)
{
   if(!engine || (!engine->music && !engine->reference) || !boundary || action < UNDA22_HOLD || action > UNDA22_MOVE)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   engine->started = true;
   *boundary = engine->music ? engine->music->direct(action) : engine->reference->direct(action);
   return UNDA22_OK;
}



/*******************************************************************************
 ** Validate capacity by division to avoid overflowing a frame-to-sample product.
 ** Keep the render loop free of allocation, I/O and shared mutable state.
 ******************************************************************************/
unda22_status unda22_render(unda22_engine* engine, float* output,
                            size_t capacity_samples, uint32_t frames)
{
   if(!engine || (!output && frames != 0))
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(frames > capacity_samples / UNDA22_CHANNELS)
   {
      return UNDA22_BUFFER_TOO_SMALL;
   }

   engine->started |= frames != 0;
   if(engine->reference)
   {
      engine->reference->render(output, frames);
      return UNDA22_OK;
   }
   if(engine->music)
   {
      engine->music->render(output, frames);
      return UNDA22_OK;
   }
   for(uint32_t i = 0; i < frames; ++i)
   {
      const auto phase = static_cast<uint32_t>(engine->probe_frame++ % UNDA22_SAMPLE_RATE);
      *output++ = probe(phase, 220.0);
      *output++ = probe(phase, 330.0);
   }
   return UNDA22_OK;
}



/*******************************************************************************
 ** Restore initial state in place so the owner keeps the same handle.
 ******************************************************************************/
unda22_status unda22_reset(unda22_engine* engine)
{
   if(!engine)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(engine->reference)
   {
      return unda22_start_rate(engine, engine->seed, {UNDA22_REFERENCE_RATE});
   }
   if(engine->music)
   {
      return unda22_start(engine, engine->seed);
   }
   engine->probe_frame = 0;
   return UNDA22_OK;
}



/*******************************************************************************
 ** Free in the same runtime that allocated the handle and invalidate the slot.
 ******************************************************************************/
unda22_status unda22_destroy(unda22_engine** owner)
{
   if(!owner)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   delete *owner;
   *owner = nullptr;
   return UNDA22_OK;
}
}

static unda22_status configure_studio(unda22_engine* engine, uint64_t tone, uint64_t end_frame, bool buffered)
{
   if(!engine || (!engine->music && !engine->reference) || !unda::valid_tone(tone))
      return UNDA22_INVALID_ARGUMENT;
   const auto minute = 60ULL * (engine->music ? UNDA22_SAMPLE_RATE : UNDA22_REFERENCE_RATE);
   if(end_frame % minute || end_frame > 240 * minute)
      return UNDA22_INVALID_ARGUMENT;
   if(engine->music)
      engine->music->configure(tone, end_frame, buffered);
   else
      engine->reference->configure(tone, end_frame, buffered);
   return UNDA22_OK;
}

unda22_status unda22_studio(unda22_engine* engine, uint64_t tone, uint64_t end_frame)
{
   return configure_studio(engine, tone, end_frame, false);
}

unda22_status unda22_studio_buffered(unda22_engine* engine, uint64_t tone, uint64_t end_frame)
{
   return configure_studio(engine, tone, end_frame, true);
}

uint64_t unda22_active_tone(const unda22_engine* engine)
{
   if(engine && engine->music)
      return engine->music->active();
   return engine && engine->reference ? engine->reference->active() : 0;
}

unda22_status unda22_restore(unda22_engine* engine, uint32_t bars, const uint32_t* actions, size_t count, uint64_t tone)
{
   if(!engine || engine->started || (!engine->music && !engine->reference) || bars > 43200 || count > 4096 || (count && !actions) || !unda::valid_tone(tone))
      return UNDA22_INVALID_ARGUMENT;
   uint32_t previous = 0;
   for(size_t i = 0; i < count; ++i)
   {
      const auto bar = actions[i] >> 2;
      if(!(actions[i] & 3) || bar <= previous || bar >= bars)
         return UNDA22_INVALID_ARGUMENT;
      previous = bar;
   }
   engine->started = true;
   if(engine->music)
      engine->music->restore(bars, {actions, count}, tone);
   else
      engine->reference->restore(bars, {actions, count}, tone);
   return UNDA22_OK;
}
