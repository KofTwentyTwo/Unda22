/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "suggestions.h"
#include <cstring>

namespace
{
bool known(uint32_t word)
{
   if(!(word & 15) || !(word & 240))
      return false;
   for(int shift = 0; shift <= 16; shift += 4)
      if(((word >> shift) & 15) > 12)
         return false;
   return true;
}

const char* part(uint32_t word)
{
   if(!(word & 0xf00))
      return "Pulse and chords";
   return (word & (1u << 22)) ? "Lead over the bass" : "Pluck over the bass";
}
}

int unda_ai_cue(unda_cue cue, unda_lines* lines)
{
   if(!lines || cue.pending || cue.held || !known(cue.now) || !known(cue.next))
      return 0;
   auto motif = cue.next & 0xfff00;
   const char* next = part(cue.next);
   if((motif & 0xf00) && (motif & 0xf000))
   {
      if(motif == (cue.now & 0xfff00))
         next = "Those notes repeat";
      else if(cue.session == cue.earlier_session && known(cue.earlier) && motif == (cue.earlier & 0xfff00))
         next = "Earlier notes return";
   }
   *lines = {};
   auto now = part(cue.now);
   std::memcpy(lines->now, now, std::strlen(now));
   std::memcpy(lines->next, next, std::strlen(next));
   return 1;
}
