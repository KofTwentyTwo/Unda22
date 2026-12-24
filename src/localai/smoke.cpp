/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "suggestions.h"
#include <chrono>
#include <cstdio>
#include <thread>

// Optional test linked to the actual desktop library. Pass an absolute
// staged directory. Do not run on a playback or UI thread.
int main(int argc, char** argv)
{
   if(argc != 2)
      return 1;
   auto ai = unda_ai_open(argv[1]);
   if(!ai)
      return 1;
   unda_settings state{0x3232323232323232ULL, 1, 0, 0};
   unda_review review{};
   auto wait = [&]
   {
      int status;
      do
      {
         std::this_thread::sleep_for(std::chrono::milliseconds(10));
         status = unda_ai_poll(ai, state, &review);
      } while(status == UNDA_BUSY);
      return status;
   };
   int correct = 0, index = 1;
   for(auto request : {"Give me 90 minutes with warmer chords and fewer lead notes",
                       "Warmer chords and fewer leads for 90 minutes.",
                       "I want 90 minutes with more warmth and less melody"})
   {
      if(unda_ai_ask(ai, state, request) == UNDA_STARTED && wait() == UNDA_REVIEW && review.changed == 262 && review.after.minutes == 90 && review.after.tone == 0x32323232323c2832ULL)
         ++correct;
      else
         std::printf("Missed case %d\n", index);
      ++index;
   }
   std::printf("Exact Studio patches: %d/3\n", correct);
   unda_ai_note(ai, state.revision, 1, "Same notes on the lead", "Those notes repeat");
   int result = wait();
   std::printf("Cue choice status: %d\n", result);
   unda_ai_close(ai);
   return correct != 3 || (result != UNDA_AUTHORED && result != UNDA_ALTERNATE);
}
