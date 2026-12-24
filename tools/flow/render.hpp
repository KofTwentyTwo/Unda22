/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */
#include <cstdio>
#include <memory>
#include <performance.hpp>
#include <string>

static_assert(unda::engine_revision == 2 && unda::content_revision == 2);

template <int Scale>
int render(char** args)
{
   const auto music = std::make_unique<unda::Performance<Scale>>(std::stoull(args[1]));
   const auto frames = std::stoull(args[3]);
   const auto file = std::fopen(args[4], "wb");
   if(!file)
   {
      return 1;
   }
   std::array<float, 2048> samples{};
   for(uint64_t pos = 0; pos < frames;)
   {
      const auto count = static_cast<uint32_t>(std::min<uint64_t>(1024, frames - pos));
      music->render(samples.data(), count);
      if(std::fwrite(samples.data(), sizeof(float) * 2, count, file) != count)
      {
         std::fclose(file);
         return 1;
      }
      pos += count;
   }
   return std::fclose(file);
}

int run(char** args)
{
   return std::stoi(args[2]) == 48000 ? render<1>(args) : render<2>(args);
}
