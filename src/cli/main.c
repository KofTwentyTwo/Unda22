/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/engine.h>

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define PROBE_FRAMES 257u

/*******************************************************************************
 ** A partial write leaves a nonfinite marker. A silent placeholder must also fail.
 ******************************************************************************/
static int render_probe(unda22_engine* engine)
{
   float first[PROBE_FRAMES * UNDA22_CHANNELS];
   float replay[PROBE_FRAMES * UNDA22_CHANNELS];
   const size_t samples = sizeof first / sizeof first[0];
   for(size_t index = 0; index < samples; ++index)
   {
      first[index] = NAN;
      replay[index] = NAN;
   }

   if(unda22_render(engine, first, samples, PROBE_FRAMES) != UNDA22_OK
      || unda22_reset(engine) != UNDA22_OK
      || unda22_render(engine, replay, samples, PROBE_FRAMES) != UNDA22_OK)
   {
      return 0;
   }

   int has_signal[UNDA22_CHANNELS] = {0};
   for(size_t index = 0; index < samples; ++index)
   {
      if(!isfinite(first[index]) || first[index] != replay[index])
      {
         return 0;
      }
      has_signal[index % UNDA22_CHANNELS] |= first[index] != 0.0f;
   }

   return has_signal[0] && has_signal[1];
}



/*******************************************************************************
 ** Use the public C declarations for every call, including the negative case.
 ******************************************************************************/
static int smoke(void)
{
   unda22_engine* engine = NULL;
   const int rendered = unda22_abi_version() == UNDA22_ABI_VERSION
      && unda22_create(UNDA22_ABI_VERSION + 1, &engine) == UNDA22_INCOMPATIBLE_ABI
      && engine == NULL
      && unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK
      && engine != NULL
      && render_probe(engine);
   const int disposed = unda22_destroy(&engine) == UNDA22_OK && engine == NULL;
   return rendered && disposed;
}



/*******************************************************************************
 ** Emit one machine-readable test result. Only --smoke is supported.
 ******************************************************************************/
int main(int argc, char** argv)
{
   if(argc != 2 || strcmp(argv[1], "--smoke") != 0)
   {
      puts("{\"usage\":\"unda22 --smoke\"}");
      return EXIT_FAILURE;
   }
   const int passed = smoke();
   printf("{\"test\":\"smoke\",\"abi\":%u,\"sampleRate\":%u,\"channels\":%u,\"passed\":%s}\n",
          UNDA22_ABI_VERSION, UNDA22_SAMPLE_RATE, UNDA22_CHANNELS, passed ? "true" : "false");
   return passed ? EXIT_SUCCESS : EXIT_FAILURE;
}
