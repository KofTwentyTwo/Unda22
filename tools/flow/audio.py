# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

"""Offline Blue Hour rendering and measurement. Never open an audio device."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from time import perf_counter

import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt

from build import OUT, ROOT

BUSES = ("mix", "pad", "melody", "kick", "bass", "drums")
GROUPS = {
   "tempo": ("112", "control", "128"),
   "accent": ("control", "sparse"),
   "voice": ("control", "trade", "light", "stay", "release", "move"),
   "pulse": ("control", "am8", "am16"),
   "tuning": ("control", "432"),
}
VARIANTS = set().union(*GROUPS.values())


def render(variant, rate, seed, bars, bus="mix", *, bypass=None, original=False):
   if variant not in VARIANTS or rate not in (48000, 96000) or bus not in BUSES:
      raise ValueError("Unsupported study")
   if not 1 <= bars <= 128 or not 0 <= seed < 2**64:
      raise ValueError("Invalid length or seed")
   bpm = int(variant) if variant in ("112", "128") else 120
   frames = bars * 240 * rate // bpm
   hz = {"am8": 8, "am16": 16}.get(variant, 0)
   if original and (variant != "control" or bus != "mix"):
      raise ValueError("Reference only renders the untreated master")
   target = "reference" if original else "study"
   binary = OUT / (target + (".exe" if os.name == "nt" else ""))
   with TemporaryDirectory(dir=OUT) as folder:
      path = Path(folder) / "bus.raw"
      args = [seed, rate, frames, path]
      if not original:
         args.extend([bpm, bus, int(variant == "sparse"), hz,
                      432 if variant == "432" else 440,
                      frames if bypass is None else bypass, variant])
      start = perf_counter()
      subprocess.run([binary, *map(str, args)], check=True)
      elapsed = perf_counter() - start
      audio = np.fromfile(path, dtype="<f4").reshape(frames, 2)
   if not np.isfinite(audio).all():
      raise ValueError("Invalid samples")
   return audio, elapsed


def envelope(audio, rate):
   block = rate // 200
   count = len(audio) // block
   if count < 200:
      raise ValueError("Need at least one second")
   windows = audio[:count * block].reshape(count, -1)
   rms = np.sqrt(np.mean(np.square(windows, dtype=float), axis=1))
   mean = rms.mean()
   spectrum = np.fft.rfft(rms - mean)
   result = {}
   for hz in (2, 4, 8, 16, 32):
      center = round(hz * count / 200)
      for index in range(center - 1, center + 2):
         value = spectrum[index]
         depth = 2 * abs(value) / (count * mean) if mean else 0
         result[f"{index * 200 / count:.6f}"] = {
            "depth": float(depth),
            "phase_rad": float(np.angle(value)) if depth > 1e-9 else None,
         }
   return result


def loudness(audio, rate):
   process = subprocess.run([
      "ffmpeg", "-nostdin", "-hide_banner", "-nostats", "-f", "f32le",
      "-ar", str(rate), "-ac", "2", "-i", "pipe:0",
      "-af", "loudnorm=print_format=json", "-f", "null", "-",
   ], input=audio.astype("<f4", copy=False).tobytes(), stderr=subprocess.PIPE, check=True)
   log = process.stderr.decode(errors="replace")
   stats = json.loads(log[log.rindex("{"):log.rindex("}") + 1])
   return float(stats["input_i"]), float(stats["input_tp"])


def analyze(audio, rate):
   lu, peak = loudness(audio, rate)
   high = butter(2, 2000, "highpass", fs=rate, output="sos")
   filtered = sosfilt(np.vstack([high, high]), audio, axis=0)
   return {
      "sha256": hashlib.sha256(audio.tobytes()).hexdigest(),
      "frames": len(audio), "LUFS": lu, "dBTP": peak,
      "max_step": float(np.max(np.abs(np.diff(audio, axis=0)))),
      "full": envelope(audio, rate), "high": envelope(filtered, rate),
      "mono": envelope(audio.mean(axis=1), rate),
   }


def tones(kind, rate, seconds=1):
   """Calibration signals only. No routing to the engine or a device."""
   t = np.arange(seconds * rate) / rate
   def sine(hz):
      return np.sin(2 * np.pi * hz * t)
   if kind == "ears":
      return np.column_stack([sine(400), sine(440)]) * 0.1
   if kind == "physical":
      mono = (sine(400) + sine(440)) * 0.05
   elif kind == "am":
      mono = (1 + 0.05 * sine(40)) * sine(420) * 0.1
   else:
      raise ValueError(kind)
   return np.column_stack([mono, mono])


def match(audio, rate, target=-20):
   measured, _ = loudness(audio, rate)
   if not np.isfinite(measured):
      raise ValueError("Cannot match silence")
   matched = audio * np.float32(10 ** ((target - measured) / 20))
   lu, peak = loudness(matched, rate)
   if abs(lu - target) > 0.099 or peak > -1:
      raise ValueError(f"Review levels {lu} LUFS, {peak} dBTP")
   return matched


def study(folder, group, seed, rate, bars, offset, bus, order_seed):
   variants = list(GROUPS[group]) if group != "baseline" else ["control"]
   np.random.default_rng(order_seed).shuffle(variants)
   folder.mkdir(parents=True, exist_ok=False)
   renderer = OUT / ("study.exe" if os.name == "nt" else "study")
   report = dict(seed=seed, rate=rate, bars=bars, offset_bars=offset, bus=bus,
                 renderer_sha256=hashlib.sha256(renderer.read_bytes()).hexdigest(),
                 order_seed=order_seed, group=group, engine=2, content=2,
                 mode="Blue Hour, automatic", format="stereo f32le",
                 revision=subprocess.check_output(["git", "rev-parse", "HEAD"],
                                                  cwd=ROOT, text=True).strip(), clips={})
   for index, variant in enumerate(variants):
      raw, wall = render(variant, rate, seed, bars + offset, bus)
      bpm = int(variant) if variant in ("112", "128") else 120
      raw = raw[offset * 240 * rate // bpm:]
      clip = raw if group == "baseline" else match(raw, rate)
      label = chr(65 + index)
      report["clips"][label] = dict(variant=variant, bpm=bpm, render_wall_s=wall,
                                    raw_sha256=hashlib.sha256(raw.tobytes()).hexdigest(),
                                    **analyze(clip, rate))
      wavfile.write(folder / f"{label}.wav", rate, clip)
   (folder / "key.json").write_text(json.dumps(report, indent=2, allow_nan=False) + "\n")


if __name__ == "__main__":
   parser = argparse.ArgumentParser()
   parser.add_argument("group", choices=["baseline", *GROUPS])
   parser.add_argument("folder", type=Path)
   parser.add_argument("--seed", type=int, default=22)
   parser.add_argument("--order-seed", type=int, required=True)
   parser.add_argument("--rate", type=int, choices=(48000, 96000), default=96000)
   parser.add_argument("--bars", type=int, default=32)
   parser.add_argument("--offset", type=int, default=0)
   parser.add_argument("--bus", choices=BUSES, default="mix")
   args = parser.parse_args()
   if args.offset < 0 or args.bars < 1 or (args.group == "voice" and args.bars + args.offset < 44):
      parser.error("Use positive bars, nonnegative offset and include the full handoff")
   study(args.folder, args.group, args.seed, args.rate, args.bars, args.offset,
         args.bus, args.order_seed)
