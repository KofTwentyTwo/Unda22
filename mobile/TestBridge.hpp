/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_MOBILE_TESTBRIDGE_HPP
#define UNDA22_MOBILE_TESTBRIDGE_HPP

#include <unda22/engine.h>

inline unda22_engine* ua_create(uint64_t seed, uint32_t rate)
{
   unda22_engine* engine = nullptr;
   if(unda22_create(UNDA22_ABI_VERSION, &engine) != UNDA22_OK
      || unda22_start_rate(engine, seed, {rate}) != UNDA22_OK)
   {
      unda22_destroy(&engine);
   }
   return engine;
}

inline void ua_destroy(unda22_engine* engine)
{
   unda22_destroy(&engine);
}

constexpr auto ua_direct = unda22_direct;
constexpr auto ua_render = unda22_render;
constexpr auto ua_cue = unda22_cue;
constexpr auto ua_event = unda22_event;

#endif
