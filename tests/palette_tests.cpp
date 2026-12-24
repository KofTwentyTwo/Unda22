/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "performance.hpp"

#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string_view>
#include <vector>

namespace
{
using unda::StudioTone;
constexpr StudioTone minimum_patch{0, 0, 0, 0, 0, 0, 0, 0};
constexpr StudioTone maximum_patch{100, 100, 100, 100, 100, 100, 100, 100};

void check(bool passed, const char* reason)
{
   if(!passed)
   {
      std::fprintf(stderr, "%s\n", reason);
      std::exit(1);
   }
}

template <int Scale>
void replay()
{
   auto one = std::make_unique<unda::Performance<Scale>>(46);
   auto split = std::make_unique<unda::Performance<Scale>>(46);
   std::vector<float> a(24000ULL * Scale), b(a.size());
   float previous = 0;
   for(auto tone : {StudioTone{}, maximum_patch, minimum_patch, StudioTone{}, StudioTone{}})
   {
      check(one->studio(tone) && split->studio(tone), "valid tone rejected");
      check(!split->studio({50, 0, 10, 70, 0, 100, 0, 101}) && !split->studio({-1}), "invalid tone accepted");
      constexpr uint32_t size = 12000 * Scale;
      one->render(a.data(), size);
      for(uint32_t i = 0; i < size; i += 137)
      {
         split->render(b.data() + 2ULL * i, std::min(137u, size - i));
      }
      check(a == b && one->event() == split->event(), "packet-dependent replay or partial edit");
      check(std::abs(a.front() - previous) < 0.06f, "jump at edit");
      previous = a[a.size() - 2];
   }
}

// Project one coherent, near-E6 oscillator onto its authored harmonics.
// Residual contains interpolation images folded back into the sampled band.
template <int Scale>
void spectrum(const unda::Wave& wave, int partial)
{
   constexpr int length = 4800 * Scale;
   double energy = 0, fundamental = 0, overtone = 0;
   for(int i = 0; i < length; ++i)
   {
      const double phase = unda::cycle(131.0 * i / length);
      const double sample = wave.read(phase);
      energy += sample * sample;
      fundamental += sample * std::sin(unda::tau * phase);
      overtone += sample * std::sin(unda::tau * phase * partial);
   }
   const auto residual = std::abs(1 - 2 * (fundamental * fundamental + overtone * overtone) / (length * energy));
   std::printf("%d kHz partial %d residual %.3g\n", 48 * Scale, partial, residual);
   check(residual < 1e-9, "unexpected folded partials");
}

void save_samples(const char* file, const std::vector<float>& output)
{
   if(file)
   {
      check(!std::filesystem::exists(file), "use an empty capture directory");
      std::ofstream stream(file, std::ios::binary | std::ios::out | std::ios::trunc);
      stream.write(reinterpret_cast<const char*>(output.data()), static_cast<std::streamsize>(output.size() * sizeof(float)));
      stream.close();
      check(stream.good(), "capture failed");
   }
}

// Eight stereo pairs per frame. Use the same note and percussion pattern for
// each bank so a change of pitch or arrangement cannot substitute for timbre.
template <int Scale>
std::vector<float> stems(StudioTone patch)
{
   unda::Rhythm<Scale> rhythm;
   unda::Palette<Scale> palette;
   check(palette.automation.set(patch), "bad stem settings");
   unda::Voice<Scale> pad, pluck, lead;
   pad.begin({unda::Part::pad, 64, 0.1f, 0, 0.8f});
   pluck.begin({unda::Part::pluck, 64, 0.1f, 0, 0.8f});
   lead.begin({unda::Part::lead, 64, 0.1f, 0, 0.8f});
   unda::Bar bar;
   bar.chord = unda::harmony[0];
   constexpr size_t count = 48000ULL * Scale;
   std::vector<float> samples;
   samples.reserve(count * 16);
   for(size_t i = 0; i < count; ++i)
   {
      if(i % (count / 8) == 0)
      {
         const unda::Pulse pulse{i, i / (count / 8), 0, 46, 47};
         rhythm.start(38, pulse, 0.8f, patch);
         palette.start(pulse, bar);
      }
      const auto& tone = palette.automation.next();
      const auto groove = rhythm.next(tone);
      unda::VoicesMix ornaments;
      palette.mix(ornaments, tone);
      for(const auto frame : {unda::Stereo{groove.kick, groove.kick}, unda::Stereo{groove.bass, groove.bass}, pluck.next(tone), pad.next(tone), lead.next(tone), ornaments.melody, groove.drums, ornaments.pad})
      {
         samples.push_back(frame.left);
         samples.push_back(frame.right);
      }
   }
   return samples;
}

template <int Scale>
void alternatives(bool capture)
{
   const auto first = stems<Scale>(minimum_patch);
   const auto second = stems<Scale>(maximum_patch);
   for(size_t role = 0; role < 8; ++role)
   {
      double a = 0, b = 0, difference = 0;
      for(size_t i = role * 2; i < first.size(); i += 16)
      {
         a += first[i] * first[i];
         b += second[i] * second[i];
         const auto delta = first[i] - second[i];
         difference += delta * delta;
      }
      check(a > 0.001 && b > 0.001 && difference > 0.001, "silent or identical alternatives");
   }
   if(capture)
   {
      save_samples("minimum_stems.f32", first);
      save_samples("maximum_stems.f32", second);
   }
}

template <int Scale>
void measure(int bar, StudioTone patch, const char* file)
{
   constexpr int rate = 48000 * Scale;
   const unda::Score score{46};
   auto band = std::make_unique<unda::Ensemble<Scale>>();
   check(band->studio(patch), "patch rejected");
   std::vector<float> output(rate * 4ULL);
   const auto notes = score.write(bar, {});
   double l = 0, r = 0, cross = 0;
   float peak = 0, jump = 0;
   const auto start = std::chrono::steady_clock::now();
   for(size_t i = 0; i < rate * 2ULL; ++i)
   {
      if(i % (rate / 8) == 0)
      {
         const auto tick = static_cast<uint64_t>(bar * 16ULL + i / (rate / 8));
         band->start({tick * (rate / 8), tick, unda::choice(46, tick, unda::Lane::melody), unda::choice(46, tick, unda::Lane::rhythm), unda::choice(46, tick, unda::Lane::timbre)}, notes);
      }
      const auto frame = band->next().master;
      for(float value : {frame.left, frame.right})
      {
         check(std::isfinite(value), "nonfinite output");
         peak = std::max(peak, std::abs(value));
      }
      if(i)
      {
         jump = std::max({jump, std::abs(frame.left - output[2 * i - 2]), std::abs(frame.right - output[2 * i - 1])});
      }
      output[2 * i] = frame.left;
      output[2 * i + 1] = frame.right;
      l += frame.left * frame.left;
      r += frame.right * frame.right;
      cross += frame.left * frame.right;
   }
   const double seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
   const double db = 10 * std::log10((l + r) / (4 * rate));
   const double correlation = cross / std::sqrt(l * r);
   std::printf("%d kHz bar %d energy %d peak %.4f step %.4f RMS %.2f dBFS correlation %.3f elapsed %.3f s\n", 48 * Scale, bar, patch.energy, static_cast<double>(peak), static_cast<double>(jump), db, correlation, seconds);
   check(peak < 0.79f && jump < 0.30f && db > -28 && db < -9 && correlation > 0, "mix outside limits");
   save_samples(file, output);
}

template <int Scale>
void suite(bool capture)
{
   unda::Automation<Scale> ramp;
   check(!ramp.active() && ramp.set(maximum_patch), "bad initial state");
   for(int i = 0; i < 2400 * Scale; ++i)
   {
      ramp.next();
   }
   check(ramp.set({}) && ramp.active(), "retarget rejected");
   float last = 0.5f;
   for(int i = 0; i < 4800 * Scale; ++i)
   {
      const auto value = ramp.next().warmth;
      check(value <= last && last - value < 0.0002f, "non-continuous ramp");
      last = value;
   }
   check(last == 0 && !ramp.active(), "neutral ramp did not settle");
   alternatives<Scale>(capture);
   replay<Scale>();
   spectrum<Scale>(unda::keys, 2);
   spectrum<Scale>(unda::reed, 3);
   spectrum<Scale>(unda::glass, 4);
   for(int bar : {0, 270})
   {
      const bool save = capture && Scale == 1 && bar == 270;
      measure<Scale>(bar, {}, save ? "flow.f32" : nullptr);
      measure<Scale>(bar, minimum_patch, save ? "minimum_patch.f32" : nullptr);
      measure<Scale>(bar, maximum_patch, save ? "maximum_patch.f32" : nullptr);
   }
}
}

int main(int argc, char** argv)
try
{
   const bool capture = argc == 2 && std::string_view(argv[1]) == "--capture";
   suite<1>(capture);
   suite<2>(false);
   return 0;
}
catch(const std::exception& error)
{
   std::fprintf(stderr, "%s\\n", error.what());
   return 1;
}
