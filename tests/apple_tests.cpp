// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

#include "UndaApple.h"
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <unda22/engine.h>

namespace
{

/*******************************************************************************
 ** Keep bridge contract checks active in optimized builds.
 ******************************************************************************/
void check(bool condition)
{
   if(!condition)
   {
      std::abort();
   }
}


/*******************************************************************************
 ** Compare the bridge with direct rendering for one seeded second and every action.
 ******************************************************************************/
void compare(uint32_t rate)
{
   constexpr uint64_t seed = 22;
   auto* session = ua_create(seed, rate);
   unda22_engine* reference = nullptr;
   check(session && unda22_create(UNDA22_ABI_VERSION, &reference) == UNDA22_OK);
   check(unda22_start_rate(reference, seed, {rate}) == UNDA22_OK);
   std::array<float, 1024> samples{};
   auto expected = samples;
   check(ua_render(session, samples.data(), 1, 1) == UNDA22_BUFFER_TOO_SMALL);
   uint64_t boundary = 0;
   check(ua_direct(session, 99, &boundary) == UNDA22_INVALID_ARGUMENT);
   double sum = 0;
   float peak = 0;
   for(uint32_t frame = 0; frame < rate;)
   {
      const auto frames = std::min(512U, rate - frame);
      check(ua_render(session, samples.data(), samples.size(), frames) == UNDA22_OK);
      check(unda22_render(reference, expected.data(), expected.size(), frames) == UNDA22_OK);
      check(samples == expected && ua_event(session) == unda22_event(reference) && ua_cue(session) == unda22_cue(reference));
      for(size_t i = 0; i < static_cast<size_t>(frames) * 2U; ++i)
      {
         peak = std::max(peak, std::abs(samples[i]));
         sum += static_cast<double>(samples[i]) * samples[i];
      }
      frame += frames;
      std::printf("%u %u %u %llu\n", rate, frame, ua_event(session), static_cast<unsigned long long>(ua_cue(session)));
   }
   check(peak > 0 && std::isfinite(sum));
   check(ua_direct(session, UNDA22_HOLD, &boundary) == UNDA22_OK);
   uint64_t target = 0;
   check(unda22_direct(reference, UNDA22_HOLD, &target) == UNDA22_OK && boundary == target);
   std::printf("%u peak %.7f rms %.7f hold %llu\n", rate, static_cast<double>(peak), std::sqrt(sum / (2.0 * rate)), static_cast<unsigned long long>(target));
   for(uint32_t action = 2; action <= 6; ++action)
   {
      const auto status = unda22_direct(reference, action, &target);
      check((ua_supports(action) != 0) == (status == UNDA22_OK));
      check(ua_direct(session, action, &boundary) == status && boundary == target);
   }
   ua_destroy(session);
   unda22_destroy(&reference);
}
}


/*******************************************************************************
 ** Reject unsupported rates before checking both supported source clocks.
 ******************************************************************************/
int main()
{
   check(ua_engine_abi() == unda22_abi_version());
   check(!ua_create(0, 44100));
   ua_destroy(nullptr);
   compare(48000);
   compare(96000);
}
