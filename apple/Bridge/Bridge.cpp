// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

#include "UndaApple.h"
#include <unda22/engine.h>

uint32_t ua_engine_abi()
{
   return unda22_abi_version();
}

ua_session* ua_create(uint64_t seed, uint32_t rate)
{
   ua_session* owner = nullptr;
   if(unda22_create(UNDA22_ABI_VERSION, &owner) != UNDA22_OK)
   {
      return nullptr;
   }
   if(unda22_start_rate(owner, seed, {rate}) != UNDA22_OK)
   {
      unda22_destroy(&owner);
   }
   return owner;
}

void ua_destroy(ua_session* session)
{
   unda22_destroy(&session);
}

int32_t ua_render(ua_session* session, float* output, size_t capacity_samples, uint32_t frames)
{
   return unda22_render(session, output, capacity_samples, frames);
}

uint32_t ua_supports(uint32_t action)
{
#ifdef UNDA22_MODE_LESS_MELODY
   if(action == UNDA22_MODE_LESS_MELODY)
   {
      return 1;
   }
#endif
#ifdef UNDA22_MODE_DEEP_FOCUS
   if(action == UNDA22_MODE_FLOW || action == UNDA22_MODE_DEEP_FOCUS)
   {
      return 1;
   }
#endif
   return action >= UNDA22_HOLD && action <= UNDA22_MOVE ? 1U : 0U;
}

int32_t ua_direct(ua_session* session, uint32_t action, uint64_t* boundary)
{
   return ua_supports(action) != 0 ? unda22_direct(session, action, boundary) : UNDA22_INVALID_ARGUMENT;
}

uint32_t ua_event(const ua_session* session)
{
   return unda22_event(session);
}

uint64_t ua_cue(const ua_session* session)
{
   return unda22_cue(session);
}
