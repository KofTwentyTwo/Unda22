# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

"""Build a private instrumented copy. Fail closed if an engine hook moves."""
from pathlib import Path
import os
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "out/flow"
SOURCE = ROOT / "src/engine"


def instrument(name, edits):
   text = (SOURCE / name).read_text()
   for old, new in edits.items():
      if text.count(old) != 1:
         raise RuntimeError(f"Review {name} hook {old!r}")
      text = text.replace(old, new)
   (OUT / name).write_text(text)


def build():
   OUT.mkdir(parents=True, exist_ok=True)
   for header in SOURCE.glob("*.hpp"):
      shutil.copyfile(header, OUT / header.name)
   instrument("performance.hpp", {
      "clock_(seed)": "clock_(seed, Tempo{trial.bpm})",
   })
   instrument("rhythm.hpp", {
      "return 440.0": "return trial.tuning",
      "hat_ = {": "if(!trial.sparse || !backbeat) hat_ = {",
      "const auto i = frame_;": """const auto elapsed = frame_;
      const auto i = elapsed * trial.bpm / 120;""",
      "frame_ = (frame_ + 1) % Kit<Scale>::beat_frames;": "++frame_;",
      # Preserve the kick's pitch and duration. Stretch the gain curves only.
      "kit.kick[i]": "elapsed < kit.kick.size() ? kit.kick[elapsed] : 0.0f",
   })
   instrument("voices.hpp", {
      "const auto mid = 0.64f": """const auto original = 0.64f""",
      "const auto side = 0.52f": """const auto mid = note.part == Part::pluck && trial.blend > 0 ?
         std::lerp(original, static_cast<float>(std::sin(tau * phase[0])), trial.blend) : original;
      const auto side = 0.52f""",
      "const auto filter = cutoff": """const auto shade = note.part == Part::pluck ? 1 - 0.78f * trial.blend :
         (pad && trial.light ? 1 - 0.18f * trial.blend : 1.0f);
      const auto filter = shade * cutoff""",
   })
   instrument("ensemble.hpp", {
      "const auto parts = voices_.next();": """auto parts = voices_.next();
      trial.process<Scale>(parts, groove);""",
      "return {dry, master_.process(groove, parts)};":
         "return {dry, trial.output(master_.process(groove, parts))};",
   })
   src = ROOT / "tools/flow"
   for target in ("reference", "study"):
      includes = [ROOT / "include", SOURCE if target == "reference" else OUT]
      if os.name == "nt":
         command = ["cl", "/nologo", "/std:c++20", "/EHsc", "/O2", "/W4", "/WX",
                    *[f"/I{i}" for i in includes], f"/Fe:{target}.exe"]
      else:
         command = ["c++", "-std=c++20", "-O2", "-Wall", "-Wextra", "-Werror",
                    *[f"-I{i}" for i in includes], "-o", target]
      subprocess.run([*command, src / f"{target}.cpp"], check=True, cwd=OUT)


if __name__ == "__main__":
   build()
