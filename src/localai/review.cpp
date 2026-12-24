/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "review.hpp"
#include <array>
#include <cctype>
#include <charconv>

namespace studio
{
bool valid(unda_settings s)
{
   for(int i = 0; i < 8; ++i)
      if(((s.tone >> (8 * i)) & 255) > 100)
         return false;
   return s.minutes >= 0 && s.minutes <= 240 && (s.locks & ~511) == 0;
}

bool same(unda_settings a, unda_settings b)
{
   return a.revision == b.revision && a.tone == b.tone && a.minutes == b.minutes && a.locks == b.locks;
}

static int get(unda_settings s, int field)
{
   return field == 8 ? s.minutes : static_cast<int>((s.tone >> (8 * field)) & 255);
}

static int changes(unda_settings a, unda_settings b)
{
   int mask = 0;
   for(int i = 0; i <= 8; ++i)
      if(get(a, i) != get(b, i))
         mask |= 1 << i;
   return mask;
}

// Consume the whole instruction. Unknown clauses, repeated axes, ambiguous
// quantities and unsupported controls cannot become a plausible partial edit.
proposal parse(unda_settings current, std::string_view request)
{
   if(!valid(current) || request.empty() || request.size() > 256)
      return {};
   if(request.back() == '.' || request.back() == '!')
      request.remove_suffix(1);
   std::string words;
   for(unsigned char c : request)
   {
      if(c == ' ' || c == ',')
      {
         if(!words.empty() && words.back() != ' ')
            words += ' ';
      }
      else if(c < 128 && std::isalnum(c))
         words += static_cast<char>(std::tolower(c));
      else
         return {};
   }
   if(words.empty())
      return {};
   if(words.back() != ' ')
      words += ' ';
   std::string_view rest = words;
   auto take = [&](std::string_view text)
   {
      if(rest.substr(0, text.size()) != text)
         return false;
      rest.remove_prefix(text.size());
      return true;
   };
   take("please ");
   if(!take("give me ") && !take("i want "))
      take("make it ");
   take("for ");
   take("the next ");
   constexpr std::array names = {"energy", "melody", "warmth", "depth", "complexity", "evolution", "emotion", "familiarity", "minutes"};
   proposal result{{current, current, 0}, "{\"version\":1"};
   while(!rest.empty())
   {
      int field = -1, value = 0;
      if(rest.front() >= '0' && rest.front() <= '9')
      {
         auto [end, error] = std::from_chars(rest.data(), rest.data() + rest.size(), value);
         if(error != std::errc{} || *end != ' ' || value < 1 || value > 240 || rest.front() == '0')
            return {};
         rest.remove_prefix(end - rest.data() + 1);
         if(!take("minutes ") && !take("minute "))
            return {};
         field = 8;
      }
      else
      {
         int step = 10;
         if(take("warmer chords ") || take("warmer "))
            field = 2;
         else if(take("fewer lead notes ") || take("fewer leads ") || take("less melody ") || take("less lead "))
         {
            field = 1;
            step = -10;
         }
         else
         {
            if(take("less ") || take("lower "))
               step = -10;
            else if(!take("more ") && !take("higher "))
               return {};
            for(int i = 0; i < 8; ++i)
               if(take(std::string(names[i]) + " "))
               {
                  field = i;
                  break;
               }
            if(field < 0)
               return {};
         }
         value = get(current, field) + step;
      }
      if((result.review.changed & (1 << field)) || !unda_ai_edit(&result.review, field, value) || value == get(current, field))
         return {};
      result.json += ",\"" + std::string(names[field]) + "\":" + std::to_string(value);
      if(rest.empty())
         break;
      if(!take("with ") && !take("and ") && !take("for "))
      {
         return {};
      }
      if(rest.empty())
         return {};
   }
   result.json += "}";
   return result.review.changed ? result : proposal{};
}

bool accept(const proposal& candidate, std::string_view answer)
{
   return candidate.review.changed && answer == "A";
}
}

int unda_ai_preview(const unda_review* review, unda_change* rows)
{
   if(!review || !rows || !studio::valid(review->before) || !studio::valid(review->after))
      return 0;
   int count = 0;
   for(int i = 0; i <= 8; ++i)
   {
      int before = studio::get(review->before, i);
      int after = studio::get(review->after, i);
      if(before != after)
         rows[count++] = {i, before, after};
   }
   return count;
}

int unda_ai_edit(unda_review* r, int field, int value)
{
   if(!r || field < 0 || field > 8 || value < 0 || value > (field == 8 ? 240 : 100) || (r->before.locks & (1 << field)) || r->before.revision != r->after.revision)
      return 0;
   if(field == 8)
      r->after.minutes = value;
   else
   {
      int shift = 8 * field;
      r->after.tone = (r->after.tone & ~(uint64_t{255} << shift)) | (static_cast<uint64_t>(value) << shift);
   }
   r->changed = studio::changes(r->before, r->after);
   return 1;
}

static int submit_review(unda_review* r, unda_settings current, unda_submit submit, void* host, bool undo)
{
   if(!r || !submit || !r->changed || !studio::valid(r->before) || !studio::valid(r->after)
      || r->before.locks != r->after.locks || (current.locks & r->changed)
      || r->changed != studio::changes(r->before, r->after)
      || undo != (r->before.revision != r->after.revision)
      || !studio::same(current, undo ? r->after : r->before))
      return 0;
   auto target = undo ? r->before : r->after;
   uint64_t revision = current.revision;
   if(!submit(host, target.tone, target.minutes, &revision))
      return 0;
   if(undo || revision == current.revision)
      *r = {};
   else
      r->after.revision = revision;
   return 1;
}

int unda_ai_apply(unda_review* r, unda_settings s, unda_submit submit, void* host)
{
   return submit_review(r, s, submit, host, false);
}

int unda_ai_undo(unda_review* r, unda_settings s, unda_submit submit, void* host)
{
   return submit_review(r, s, submit, host, true);
}
