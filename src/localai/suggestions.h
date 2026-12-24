/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#pragma once
#include <stdint.h>

#if defined(_WIN32) && defined(UNDA_IMPORT)
#   define U22_AI __declspec(dllimport)
#elif defined(_WIN32)
#   define U22_AI __declspec(dllexport)
#else
#   define U22_AI __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C"
{
#endif

typedef struct unda_ai unda_ai;

// Studio v1 bytes from least significant to most, followed by total minutes.
// Increment revision for session, preset, pending, lock and transport changes.
// Bit 8 locks duration. While held the host queues accepted edits via Studio.
typedef struct unda_settings
{
   uint64_t tone, revision;
   int32_t minutes, locks;
} unda_settings;

typedef struct unda_review
{
   unda_settings before, after;
   int32_t changed;
} unda_review;

// Supply the submitted cue words and a previously heard word. Session IDs
// must change on restart or seed change. Keep authored wording on zero.
typedef struct unda_cue
{
   uint64_t session, earlier_session;
   uint32_t now, next, earlier, held, pending;
} unda_cue;
typedef struct unda_lines
{
   char now[32], next[32];
} unda_lines;
U22_AI int unda_ai_cue(unda_cue cue, unda_lines* lines);

enum unda_result
{
   UNDA_BUSY,
   UNDA_CLARIFY,
   UNDA_REVIEW,
   UNDA_ALTERNATE,
   UNDA_AUTHORED,
   UNDA_UNAVAILABLE,
   UNDA_STARTED
};

// One owner on the control thread. Copy UTF-8 input on submit. A null handle
// means unavailable. Destroy joins the worker and releases weights on quit.
U22_AI unda_ai* unda_ai_open(const char* installed_directory);
U22_AI void unda_ai_close(unda_ai* ai);
U22_AI void unda_ai_cancel(unda_ai* ai);
U22_AI int unda_ai_ask(unda_ai* ai, unda_settings current, const char* request);
// Supply two trusted, equivalent descriptions from the same four-bar snapshot.
// Show authored text immediately. Invalidate revision on pause, hold or new cue.
U22_AI int unda_ai_note(unda_ai* ai, uint64_t revision, int enabled_visible, const char* authored, const char* alternate);
U22_AI int unda_ai_poll(unda_ai* ai, unda_settings current, unda_review* review);
// Return only changed fields. Supply space for nine entries.
typedef struct unda_change
{
   int32_t field, previous, proposed;
} unda_change;
U22_AI int unda_ai_preview(const unda_review* review, unda_change* rows);
// Edit 0..7 or minutes (8). A zero mask disables Apply.
U22_AI int unda_ai_edit(unda_review* review, int field, int value);
// Return 1 only on acceptance. Submit atomically via the normal Studio command,
// including its pending/hold behavior. Return the resulting revision.
typedef int (*unda_submit)(void*, uint64_t tone, int minutes, uint64_t* revision);
U22_AI int unda_ai_apply(unda_review* review, unda_settings current, unda_submit submit, void* host);
U22_AI int unda_ai_undo(unda_review* review, unda_settings current, unda_submit submit, void* host);

#ifdef __cplusplus
}
#endif
