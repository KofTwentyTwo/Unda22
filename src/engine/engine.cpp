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
   if(!engine || (!engine->music && !engine->reference) || !boundary || action < UNDA22_HOLD || action > UNDA22_MODE_LESS_MELODY)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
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
