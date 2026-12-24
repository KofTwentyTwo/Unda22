// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

#ifndef UNDA_APPLE_H
#define UNDA_APPLE_H
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C"
{
#endif

// Loaded synthesis ABI for diagnostics. No session or audio device required.
uint32_t ua_engine_abi(void);

// Static C ABI. Serialize all operations per session on a non-device worker.
// Create returns null on failure. Release the single owner exactly once.
typedef struct unda22_engine ua_session;
ua_session* ua_create(uint64_t seed, uint32_t rate);
void ua_destroy(ua_session* session);

// Capacity counts floats. Stereo frames use the source clock (48000 or 96000).
// Status is the engine status, zero on success. No borrowed storage escapes.
int32_t ua_render(ua_session* session, float* output, size_t capacity_samples, uint32_t frames);

// Hold, release and move are 1..3. Query optional modes before exposing them.
// Boundary receives the first affected source frame on success.
uint32_t ua_supports(uint32_t action);
int32_t ua_direct(ua_session* session, uint32_t action, uint64_t* boundary);

// Snapshot the packed engine event and four-bar forecast after rendering.
uint32_t ua_event(const ua_session* session);
uint64_t ua_cue(const ua_session* session);

#ifdef __cplusplus
}
#endif
#endif
