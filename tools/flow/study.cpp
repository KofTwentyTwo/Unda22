/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */
#define _CRT_SECURE_NO_WARNINGS
#include <algorithm>
#include <cassert>
#include <cmath>
#include <cstdint>
#include <numbers>
#include <string_view>

struct Trial
{
   unsigned bpm = 120;
   double tuning = 440;
   bool sparse = false;
   bool light = false;
   double hz = 0;
   uint64_t frame = 0;
   uint64_t end = 0;
   uint64_t bypass = 0;
   std::string_view direction;
   std::string_view pending;
   bool held = false;
   double answer = -1;
   float blend = 0;
   std::string_view bus;
   float left = 0;
   float right = 0;

   template <int Scale, typename Parts, typename Groove>
   void process(Parts& parts, const Groove& groove)
   {
      constexpr double rate = 48000 * Scale;
      const double time = static_cast<double>(frame) / rate;
      // Queue requests halfway through a bar. Consume only at a downbeat.
      // Paused transport submits no frames, so neither cues nor tails advance.
      constexpr uint64_t duration = 96000 * Scale;
      if(frame % duration == duration / 2)
      {
         const auto next = frame / duration + 1;
         if(next == 16 && direction == "move")
         {
            pending = "move";
         }
         if(next == 32 && (direction == "stay" || direction == "release"))
         {
            pending = "stay";
         }
         if(next == 40 && direction == "release")
         {
            pending = "release";
         }
      }
      if(frame % duration == 0 && answer < 0)
      {
         held = pending == "stay" || (held && pending.empty());
         if(!held && (!pending.empty() || (frame == 32 * duration && (direction == "trade" || light))))
         {
            answer = time;
         }
         pending = {};
      }
      if(answer >= 0)
      {
         const auto x = std::clamp((time - answer) / 8, 0.0, 1.0);
         blend = static_cast<float>(x * x * (3 - 2 * x));
      }
      if(hz && frame < bypass)
      {
         const auto edge = std::min(frame, end - frame - 1);
         const double fade = std::min(1.0, static_cast<double>(edge) / (rate * 0.25));
         const auto gain = static_cast<float>(1 + 0.05 * fade * fade * (3 - 2 * fade) * std::sin(2 * std::numbers::pi * hz * time));
         parts.pad.left *= gain;
         parts.pad.right *= gain;
      }
      ++frame;
      if(bus == "pad")
      {
         left = parts.pad.left;
         right = parts.pad.right;
      }
      else if(bus == "melody" || bus == "drums")
      {
         const auto pair = bus == "melody" ? parts.melody : groove.drums;
         left = pair.left;
         right = pair.right;
      }
      else if(bus == "kick" || bus == "bass")
      {
         left = right = bus == "kick" ? groove.kick : groove.bass;
      }
   }

   template <typename Stereo>
   Stereo output(Stereo master) const
   {
      return bus == "mix" ? master : Stereo{left, right};
   }
};

Trial trial;
#include "render.hpp"

// Walk cue boundaries without rendering a long listening session.
int check()
{
   unda::VoicesMix parts{};
   unda::Groove groove{};
   for(auto direction : {"trade", "stay", "release", "move", "control"})
   {
      Trial test;
      test.direction = direction;
      for(uint64_t half = 0; half <= 88; ++half)
      {
         test.frame = half * 48000;
         test.process<1>(parts, groove);
         if(half == 31 && test.direction == "move")
         {
            assert(test.pending == "move" && test.blend == 0);
         }
         const auto begin = test.direction == "trade" ? 64 : test.direction == "release" ? 80
            : test.direction == "move"                                                   ? 32
                                                                                         : 100;
         const auto elapsed = static_cast<int>(half) - begin;
         assert(elapsed <= 0 ? test.blend == 0 : elapsed >= 8 ? test.blend == 1
                                                              : test.blend > 0 && test.blend < 1);
      }
   }
   return 0;
}

int main(int argc, char** args)
{
   if(argc == 2 && std::string_view(args[1]) == "check")
   {
      return check();
   }
   if(argc != 12)
   {
      return 1;
   }
   trial.end = std::stoull(args[3]);
   trial.bpm = static_cast<unsigned>(std::stoul(args[5]));
   trial.bus = args[6];
   trial.sparse = std::stoi(args[7]) != 0;
   trial.hz = std::stod(args[8]);
   trial.tuning = std::stod(args[9]);
   trial.bypass = std::stoull(args[10]);
   trial.direction = args[11];
   trial.light = trial.direction == "light";
   return trial.bpm == 112 || trial.bpm == 120 || trial.bpm == 128 ? run(args) : 1;
}
