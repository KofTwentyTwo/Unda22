/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_PLAYER_H
#define UNDA22_PLAYER_H

#include <unda22/engine.h>

#ifdef UNDA22_BUILD_PLAYER
#   define UNDA22_PLAYER_API __declspec(dllexport)
#else
#   define UNDA22_PLAYER_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C"
{
#endif

#define UNDA22_PLAYER_ABI 8u
#define UNDA22_PAUSED 0u
#define UNDA22_PLAYING 1u
#define UNDA22_DEVICE_LOST 2u
#define UNDA22_PLAYER_UNAVAILABLE INT32_C(5)



/*******************************************************************************
 ** One owner per player. Serialize control calls, including disposal.
 ******************************************************************************/
typedef struct unda22_player unda22_player;



/*******************************************************************************
 ** Source and device mix fields are separate. Zero mix fields mean unknown.
 ** Position counts consumed source frames, not frames rendered in advance.
 ** Phrase origin is the last submitted Move or release. Answering covers
 ** only the eight bars of a Move that has not been held or superseded.
 ******************************************************************************/
typedef struct unda22_playback_info
{
   uint64_t position;
   uint64_t underruns;
   uint64_t late_renders;
   uint32_t buffered_frames;
   uint32_t state;
   uint32_t source_rate;
   uint32_t mix_rate;
   uint32_t mix_channels;
   uint32_t mix_bits;
   int32_t device_error;
   uint32_t active;
   uint32_t held;
   uint32_t pending;
   uint32_t musical_event;
   uint32_t answering;
   uint64_t phrase_origin;
   /* The unda22_cue pair at the last submitted sixteenth. */
   uint32_t current_music;
   uint32_t upcoming_music;
   /* Submitted UNDA22_MODE_* and the independent request (0 when settled). */
   uint32_t mode;
   uint32_t pending_mode;
} unda22_playback_info;



/*******************************************************************************
 ** Create a paused player. No sound is submitted until explicit play.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_create(uint32_t version, unda22_player** destination, uint64_t seed);



/*******************************************************************************
 ** Request play or pause. Only an explicit play may recover a lost route.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_play(unda22_player* player, uint32_t play);



/*******************************************************************************
 ** Resume a paused stream from a media key. A fault or stale command is
 ** a no-op. Never select an output that the listener has not approved.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_resume(unda22_player* player);



/*******************************************************************************
 ** Set finite linear gain in [0,1] on the consumer. Zero still advances time.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_volume(unda22_player* player, float gain);



/*******************************************************************************
 ** Invalidate an endpoint on suspend. Require explicit resume afterwards.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_interrupt(unda22_player* player);



/*******************************************************************************
 ** Schedule a direction or listening mode independently of play, pause and volume.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_direct(unda22_player* player, uint32_t action);



/*******************************************************************************
 ** Read a lock-free observational snapshot. No pointer is retained.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_query(const unda22_player* player, unda22_playback_info* output);



/*******************************************************************************
 ** Select a native 48000 or 96000 Hz source. The original create uses 48000.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_create_rate(uint32_t version, unda22_player** destination, uint64_t seed, uint32_t hz);



/*******************************************************************************
 ** Read up to 8192 submitted stereo frames ending at a recent snapshot position.
 ** Discard the entire result on failure. Samples precede the listener's volume.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_samples(const unda22_player* player, uint64_t end, float* output, size_t samples);



/*******************************************************************************
 ** Stop both workers before releasing any borrowed buffer or handle.
 ******************************************************************************/
UNDA22_PLAYER_API unda22_status unda22_player_destroy(unda22_player** owner);

#ifdef __cplusplus
}
#endif
#endif
