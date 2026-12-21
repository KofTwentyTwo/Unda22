/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_ENGINE_H
#define UNDA22_ENGINE_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#   if defined(UNDA22_BUILD_DLL)
#      define UNDA22_API __declspec(dllexport)
#   else
#      define UNDA22_API __declspec(dllimport)
#   endif
#elif defined(__GNUC__)
#   define UNDA22_API __attribute__((visibility("default")))
#else
#   define UNDA22_API
#endif

#ifdef __cplusplus
extern "C"
{
#endif

#define UNDA22_ABI_VERSION 3u
#define UNDA22_ENGINE_REVISION 3u
#define UNDA22_CONTENT_REVISION 3u
#define UNDA22_SAMPLE_RATE 48000u
#define UNDA22_REFERENCE_RATE 96000u
#define UNDA22_CHANNELS 2u
#define UNDA22_CONTINUE 0u
#define UNDA22_HOLD 1u
#define UNDA22_FLOW 2u
#define UNDA22_MOVE 3u
#define UNDA22_MODE_FLOW 4u
#define UNDA22_MODE_DEEP_FOCUS 5u
#define UNDA22_MODE_LESS_MELODY 6u



/*******************************************************************************
 ** Only the library knows the layout. Callers own one handle per session.
 ******************************************************************************/
typedef struct unda22_engine unda22_engine;



/*******************************************************************************
 ** Distinguish a synthesis frequency from a numeric session seed.
 ******************************************************************************/
typedef struct unda22_rate
{
   uint32_t hz;
} unda22_rate;



/*******************************************************************************
 ** Keep status values fixed-width across C, C++ and the future managed host.
 ******************************************************************************/
typedef int32_t unda22_status;



/*******************************************************************************
 ** The numeric values are part of the ABI and cannot be reused.
 ******************************************************************************/
#define UNDA22_OK INT32_C(0)
#define UNDA22_INVALID_ARGUMENT INT32_C(1)
#define UNDA22_INCOMPATIBLE_ABI INT32_C(2)
#define UNDA22_OUT_OF_MEMORY INT32_C(3)
#define UNDA22_BUFFER_TOO_SMALL INT32_C(4)



/*******************************************************************************
 ** Report the loaded library version before creating any session state.
 ******************************************************************************/
UNDA22_API uint32_t unda22_abi_version(void);



/*******************************************************************************
 ** Read on the render owner only. The last sixteenth packs bass, pluck,
 ** lead and energy from the least significant byte to the most significant.
 ******************************************************************************/
UNDA22_API uint32_t unda22_event(const unda22_engine* engine);



/*******************************************************************************
 ** Render owner only. Low and high words describe this and the following
 ** four bars. A hold clears the pair during the echo and any partial passage.
 ** At the next four-bar boundary it describes the held loop, including its
 ** variations. Zero means no forecast is available. Each word
 ** starts with five nibbles, C=1 through B=12, missing=0. Two bass roots
 ** precede up to three foreground notes. Bits 20/21 flag a net rise/fall,
 ** 22/23 lead in one or multiple bars, 24 a final bar without new melodic
 ** attacks, 25 an upper lead octave and 26 an upper pluck octave.
 ** Bits 27-28 give extra percussion subdivisions, 29-31 the energy band,
 ** both on the first downbeat of the passage.
 ******************************************************************************/
UNDA22_API uint64_t unda22_cue(const unda22_engine* engine);



/*******************************************************************************
 ** Pass UNDA22_ABI_VERSION and an empty handle slot. Failure preserves the slot.
 ** The DLL owns the allocation. Serialize calls on a given handle.
 ******************************************************************************/
UNDA22_API unda22_status unda22_create(uint32_t abi_version, unda22_engine** destination);



/*******************************************************************************
 ** Switch from the diagnostic to Blue Hour, starting at frame zero. All seeds
 ** are valid, including zero. Call on the owning worker before rendering.
 ******************************************************************************/
UNDA22_API unda22_status unda22_start(unda22_engine* engine, uint64_t seed);



/*******************************************************************************
 ** Start a native stereo master at 48000 or 96000 Hz. All subsequent frame
 ** counts, including transition boundaries, use this clock until the next start.
 ******************************************************************************/
UNDA22_API unda22_status unda22_start_rate(unda22_engine* engine, uint64_t seed, unda22_rate rate);



/*******************************************************************************
 ** Request a phrase direction or a listening mode on the render owner.
 ** UNDA22_FLOW releases a hold. UNDA22_MODE_FLOW restores the default
 ** arrangement. LESS_MELODY keeps the lead downbeats. The last mode
 ** request wins. A hold defers it until Release or Move.
 ** Return the next decision frame. Keep the first bar intact.
 ******************************************************************************/
UNDA22_API unda22_status unda22_direct(unda22_engine* engine, uint32_t action, uint64_t* boundary);



/*******************************************************************************
 ** Write native-rate interleaved stereo floats to caller-owned memory.
 ** Capacity counts samples. The DLL never retains the pointer. Zero frames
 ** allow a null output. Failure preserves the buffer and render position.
 ******************************************************************************/
UNDA22_API unda22_status unda22_render(unda22_engine* engine, float* output,
                                       size_t capacity_samples, uint32_t frames);



/*******************************************************************************
 ** Restart the same performance without replacing the handle.
 ******************************************************************************/
UNDA22_API unda22_status unda22_reset(unda22_engine* engine);



/*******************************************************************************
 ** Release the allocation in its own DLL and clear the caller's handle.
 ** An empty slot is safe to dispose again. Borrowed copies become invalid.
 ******************************************************************************/
UNDA22_API unda22_status unda22_destroy(unda22_engine** owner);

#ifdef __cplusplus
}
#endif
#endif
