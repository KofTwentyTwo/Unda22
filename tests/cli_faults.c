/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/engine.h>

#include <math.h>
#include <stdlib.h>
#include <string.h>

/* One process and one test instance per smoke probe. No test controls ship in the engine. */
struct unda22_engine
{
   char mode[24];
   int replay;
};



uint32_t unda22_abi_version(void)
{
   return UNDA22_ABI_VERSION;
}



unda22_status unda22_create(uint32_t abi_version, unda22_engine** destination)
{
   static unda22_engine instance;
   if(abi_version != UNDA22_ABI_VERSION)
   {
      return UNDA22_INCOMPATIBLE_ABI;
   }
   size_t length = 0;
   if(getenv_s(&length, instance.mode, sizeof instance.mode, "UNDA22_TEST_FAULT") != 0 || length == 0)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   instance.replay = 0;
   *destination = &instance;
   return UNDA22_OK;
}



unda22_status unda22_reset(unda22_engine* engine)
{
   engine->replay = 1;
   return strcmp(engine->mode, "reset") == 0 ? UNDA22_INVALID_ARGUMENT : UNDA22_OK;
}



unda22_status unda22_render(unda22_engine* engine, float* output, size_t capacity_samples, uint32_t frames)
{
   const char* mode = engine->mode;
   if(frames > capacity_samples / UNDA22_CHANNELS)
   {
      return UNDA22_BUFFER_TOO_SMALL;
   }
   if(frames == 0 || strcmp(mode, engine->replay ? "replay" : "render") == 0)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   const size_t samples = (size_t)frames * UNDA22_CHANNELS;
   const size_t limit = strcmp(mode, "partial") == 0 ? samples - 1 : samples;
   for(size_t index = 0; index < limit; ++index)
   {
      const char* opposite = index % 2 == 0 ? "right_only" : "left_only";
      output[index] = strcmp(mode, "silent") == 0 || strcmp(mode, opposite) == 0 ? 0.0f : 0.25f;
   }
   if(strcmp(mode, "nonfinite") == 0)
   {
      output[0] = INFINITY;
   }
   if(engine->replay && strcmp(mode, "changed") == 0)
   {
      output[samples - 1] = -0.25f;
   }
   return UNDA22_OK;
}



unda22_status unda22_destroy(unda22_engine** owner)
{
   *owner = NULL;
   return UNDA22_OK;
}



/* The probe has no PCM mode. */
unda22_status unda22_start_rate(unda22_engine* engine, uint64_t seed, unda22_rate rate)
{
   (void)engine;
   (void)seed;
   (void)rate;
   return UNDA22_INVALID_ARGUMENT;
}
