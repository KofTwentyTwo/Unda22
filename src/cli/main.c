/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include <unda22/engine.h>

#include <errno.h>
#include <math.h>

#if defined(_WIN32)
#   include <fcntl.h>
#   include <io.h>
#endif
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
 ** Accept unsigned decimal inputs only. Empty strings and overflows fail closed.
 ******************************************************************************/
static int decimal(const char* text, uint64_t* out)
{
   char* end = NULL;
   if(!text[0] || strspn(text, "0123456789") != strlen(text))
   {
      return 0;
   }
   errno = 0;
   *out = strtoull(text, &end, 10);
   return errno == 0 && *end == '\0';
}



/*******************************************************************************
 ** Convert the bounded float master once to packed signed 24-bit little endian.
 ** Keep exact bytes so the file encoder can prove the decoded result.
 ******************************************************************************/
static void pack(uint8_t* output, const float* input, size_t samples)
{
   for(size_t i = 0; i < samples; ++i)
   {
      float sample = fmaxf(-1.0f, fminf(input[i], 8388607.0f / 8388608.0f));
      const uint32_t word = (uint32_t)(int32_t)lroundf(sample * 8388608.0f);
      *output++ = (uint8_t)word;
      *output++ = (uint8_t)(word >> 8);
      *output++ = (uint8_t)(word >> 16);
   }
}



/*******************************************************************************
 ** The console host owns I/O. Refuse accidental binary output to a terminal.
 ** A broken pipe or full disk fails the export even on the final buffered write.
 ******************************************************************************/
static int pcm(const char* seed_text, const char* duration_text, const char* rate_text)
{
   uint64_t seed = 0;
   uint64_t seconds = 0;
   uint64_t hz = UNDA22_SAMPLE_RATE;
   if(!decimal(seed_text, &seed) || !decimal(duration_text, &seconds) || seconds == 0 || seconds > 86400)
   {
      return 0;
   }
   if(rate_text && (!decimal(rate_text, &hz) || (hz != UNDA22_SAMPLE_RATE && hz != UNDA22_REFERENCE_RATE)))
   {
      return 0;
   }
#if defined(_WIN32)
   if(_isatty(_fileno(stdout)) || _setmode(_fileno(stdout), _O_BINARY) == -1)
   {
      return 0;
   }
#endif
   unda22_engine* engine = NULL;
   const unda22_rate rate = {(uint32_t)hz};
   int ok = unda22_create(UNDA22_ABI_VERSION, &engine) == UNDA22_OK && unda22_start_rate(engine, seed, rate) == UNDA22_OK;
   uint64_t remaining = seconds * hz;
   float buffer[4096 * UNDA22_CHANNELS];
   uint8_t packed[4096 * UNDA22_CHANNELS * 3];
   while(ok && remaining != 0)
   {
      const uint32_t count = remaining < 4096 ? (uint32_t)remaining : 4096u;
      const size_t samples = (size_t)count * UNDA22_CHANNELS;
      ok = unda22_render(engine, buffer, samples, count) == UNDA22_OK;
      if(ok)
      {
         pack(packed, buffer, samples);
         ok = fwrite(packed, 3, samples, stdout) == samples;
      }
      remaining -= count;
   }
   return unda22_destroy(&engine) == UNDA22_OK && ok && fflush(stdout) == 0;
}



/*******************************************************************************
 ** Smoke returns JSON. PCM output contains no text, only sample bytes.
 ******************************************************************************/
int main(int argc, char** argv)
{
   if((argc == 4 || argc == 5) && strcmp(argv[1], "--pcm") == 0)
   {
      return pcm(argv[2], argv[3], argc == 5 ? argv[4] : NULL) ? EXIT_SUCCESS : EXIT_FAILURE;
   }
   if(argc != 2 || strcmp(argv[1], "--smoke") != 0)
   {
      fputs("{\"usage\":\"unda22 --smoke | --pcm SEED SECONDS [48000|96000]\"}\n", stderr);
      return EXIT_FAILURE;
   }
   const int passed = smoke();
   printf("{\"test\":\"smoke\",\"abi\":%u,\"engine\":%u,\"content\":%u,\"sampleRate\":%u,\"channels\":%u,\"passed\":%s}\n",
          UNDA22_ABI_VERSION, UNDA22_ENGINE_REVISION, UNDA22_CONTENT_REVISION, UNDA22_SAMPLE_RATE, UNDA22_CHANNELS, passed ? "true" : "false");
   return passed ? EXIT_SUCCESS : EXIT_FAILURE;
}
