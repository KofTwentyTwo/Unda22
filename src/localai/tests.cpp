/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "review.hpp"
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <thread>

#define CHECK(condition)                                                     \
   do                                                                        \
   {                                                                         \
      if(!(condition))                                                       \
      {                                                                      \
         std::fprintf(stderr, "Failed line %d: %s\n", __LINE__, #condition); \
         std::exit(1);                                                       \
      }                                                                      \
   } while(false)

int submit(void* host, uint64_t tone, int minutes, uint64_t* revision)
{
   auto& state = *static_cast<unda_settings*>(host);
   state.tone = tone;
   state.minutes = minutes;
   *revision = ++state.revision;
   return 1;
}

int wait(unda_ai* ai, unda_settings state, unda_review& r)
{
   int status;
   do
   {
      std::this_thread::sleep_for(std::chrono::milliseconds(10));
      status = unda_ai_poll(ai, state, &r);
   } while(status == UNDA_BUSY);
   std::printf("Result %d, mask %d\n", status, r.changed);
   return status;
}

int main(int argc, char** argv)
{
   constexpr unda_settings initial{0x3232323232323232ULL, 7, 0, 0};
   auto current = initial;
   constexpr auto example = "Give me 90 minutes with warmer chords and fewer lead notes";
   for(auto request : {example, "Warmer chords and fewer leads for 90 minutes.", "I want 90 minutes with more warmth and less melody"})
   {
      auto p = studio::parse(initial, request);
      CHECK(p.review.changed == 262 && p.review.after.minutes == 90 && p.review.after.tone == 0x32323232323c2832ULL);
      CHECK(studio::accept(p, "A"));
      for(auto bad : {"{}", "{\"version\":2}", "{\"minutes\":-1}", "{\"version\":1,\"tempo\":99}"})
         CHECK(!studio::accept(p, bad));
   }
   for(auto bad : {"", "maybe", "0 minutes", "241 minutes", "-1 minute", "9.5 minutes", "1 hour", "warmer and less warmth", "more energy and faster", "open a file", "less melody and more melody", "90 minutes and 5 minutes", "more gain", "more tempo", "warmer and"})
      CHECK(!studio::parse(initial, bad).review.changed);
   current.locks = 2;
   CHECK(!studio::parse(current, example).review.changed);
   current = initial;
   auto r = studio::parse(initial, example).review;
   CHECK(!unda_ai_edit(&r, 8, 241) && !unda_ai_edit(&r, 1, -1) && !unda_ai_edit(&r, 9, 1));
   CHECK(unda_ai_edit(&r, 2, 72));
   unda_change rows[9]{};
   CHECK(unda_ai_preview(&r, rows) == 3);
   CHECK(rows[0].field == 1 && rows[0].previous == 50 && rows[0].proposed == 40);
   CHECK(rows[1].field == 2 && rows[1].previous == 50 && rows[1].proposed == 72);
   CHECK(rows[2].field == 8 && rows[2].previous == 0 && rows[2].proposed == 90);
   current.revision++;
   CHECK(!unda_ai_apply(&r, current, submit, &current));
   current = initial;
   CHECK(!unda_ai_apply(&r, current, [](void*, uint64_t, int, uint64_t*)
                        { return 0; }, nullptr));
   CHECK(unda_ai_apply(&r, current, submit, &current));
   CHECK(current.minutes == 90 && current.tone == 0x3232323232482832ULL);
   CHECK(!unda_ai_apply(&r, current, submit, &current) && !unda_ai_edit(&r, 2, 10));
   CHECK(unda_ai_undo(&r, current, submit, &current));
   CHECK(current.tone == initial.tone && current.minutes == 0 && !r.changed);
   CHECK(!unda_ai_open("relative"));
   unda_lines lines{};
   unda_cue cue{9, 9, 0x1234, 0x3434, 0x3434, 0, 0};
   CHECK(unda_ai_cue(cue, &lines) && std::string_view(lines.next) == "Earlier notes return");
   cue.earlier_session++;
   CHECK(unda_ai_cue(cue, &lines) && std::string_view(lines.next) == "Pluck over the bass");
   cue.next = cue.now;
   CHECK(unda_ai_cue(cue, &lines) && std::string_view(lines.next) == "Those notes repeat");
   cue.held = 1;
   CHECK(!unda_ai_cue(cue, &lines));
   cue.held = 0;
   cue.pending = 2;
   CHECK(!unda_ai_cue(cue, &lines));
   CHECK(argc >= 2);
   auto ai = unda_ai_open(argv[1]);
   CHECK(ai);
   CHECK(unda_ai_note(ai, 7, 0, "A", "B") == UNDA_AUTHORED);
   CHECK(unda_ai_ask(ai, initial, "more tempo") == UNDA_CLARIFY);
   CHECK(unda_ai_ask(ai, initial, example) == UNDA_STARTED);
   CHECK(unda_ai_poll(ai, current, &r) == UNDA_UNAVAILABLE);
   unda_ai_close(ai);
   ai = unda_ai_open(argv[1]);
   CHECK(unda_ai_ask(ai, initial, example) == UNDA_STARTED);
   CHECK(wait(ai, initial, r) == (argc > 2 ? UNDA_REVIEW : UNDA_UNAVAILABLE));
   if(argc > 2)
      CHECK(r.changed == 262 && r.after.minutes == 90);
   CHECK(unda_ai_note(ai, 7, 1, "The tune returns", "Back to the tune") == UNDA_AUTHORED);
   unda_ai_cancel(ai);
   CHECK(unda_ai_poll(ai, initial, &r) == UNDA_UNAVAILABLE);
   unda_ai_close(ai);
}
