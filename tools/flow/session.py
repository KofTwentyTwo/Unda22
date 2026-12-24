# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

"""Voluntary listener worksheets and a session-only Studio review prototype."""
import argparse
import csv
from dataclasses import dataclass, replace
import json
from pathlib import Path

TASKS = ("routine implementation", "unfamiliar debugging")
FIELDS = ("platform", "task", "condition", "never settled", "estimated onset",
          "early distraction", "late distraction", "fatigue", "voluntary return",
          "preference", "errors", "correctness", "rework", "completion", "limitations")
QUICK = ("platform", "clip", "recognized change", "buzz", "intrusive fills",
         "fatigue", "distraction", "preference", "stop reason")


def orders(items):
   """Williams design. Each ordered pair occurs equally often across rows."""
   n = len(items)
   if n < 2 or len(set(items)) != n:
      raise ValueError("Need distinct conditions")
   row = [i // 2 if i % 2 == 0 else n - (i + 1) // 2 for i in range(n)]
   rows = [[items[(i + shift) % n] for i in row] for shift in range(n)]
   return rows + [r[::-1] for r in rows] if n % 2 else rows


def sheet(path, fields, rows):
   with path.open("x", encoding="utf-8", newline="") as stream:
      writer = csv.writer(stream)
      writer.writerow(fields)
      for row in rows:
         writer.writerow([*row, *([""] * (len(fields) - len(row)))])


def prepare(folder, platform, block):
   report = json.loads((folder / "key.json").read_text())
   if report["bus"] != "mix" or report["group"] == "baseline":
      raise ValueError("Choose a matched master comparison")
   labels = list(report["clips"])
   schedule = orders([*labels, "silence", "preferred instrumental"])
   dest = folder / f"{platform}-{block}"
   dest.mkdir()
   quick = orders(labels)
   sheet(dest / "quick.csv", QUICK, [(platform, c) for c in quick[block % len(quick)]])
   tasks = TASKS if block % 2 == 0 else TASKS[::-1]
   rows = [(platform, task, c) for task in tasks
           for c in schedule[(block + TASKS.index(task)) % len(schedule)]]
   sheet(dest / "work.csv", FIELDS, rows)
   sheet(dest / "decisions.csv", ("platform", "clip", "keep/revise/defer", "reason", "risk"),
         [(platform, c) for c in labels])


@dataclass(frozen=True)
class Settings:
   focus: str = "Flow"
   less_melody: bool = False
   direction: str = "Continue"


CHOICES = {
   "Flow": {"focus": "Flow"},
   "Deep Focus": {"focus": "Deep Focus"},
   "Less melody": {"less_melody": True},
   "Restore melody": {"less_melody": False},
   "Stay here": {"direction": "Stay here"},
   "Move on": {"direction": "Move on"},
   "Continue": {"direction": "Continue"},
}


class Studio:
   def __init__(self):
      self.current = Settings()
      self.pending = None
      self.history = []
      self.paused = False
      self.silent = False

   def preview(self, choice, source="manual"):
      self.pending = None
      if source not in ("manual", "suggestion") or choice not in CHOICES:
         raise ValueError("Unsupported request")
      self.pending = replace(self.current, **CHOICES[choice])
      return self.current, self.pending

   def apply(self):
      if self.pending is None:
         raise ValueError("Preview a choice first")
      if self.current != self.pending:
         self.history.append(self.current)
         self.current = self.pending
      self.pending = None

   def undo(self):
      self.pending = None
      if self.history:
         self.current = self.history.pop()


def review():
   studio = Studio()
   print("Choices", ", ".join(CHOICES))
   print("Prefix a choice with '? ' to simulate a suggestion. Commands include "
         "apply, cancel, undo, pause, silence and quit.")
   while True:
      print(studio.current, "paused", studio.paused, "silent", studio.silent)
      try:
         command = input("> ").strip()
         if command == "quit":
            return
         if command == "pause":
            studio.paused = not studio.paused
         elif command == "silence":
            studio.silent = not studio.silent
         elif command == "cancel":
            studio.pending = None
         elif command == "undo":
            studio.undo()
         elif command == "apply":
            studio.apply()
         else:
            source = "suggestion" if command.startswith("? ") else "manual"
            before, after = studio.preview(command.removeprefix("? "), source)
            print(source, before, "->", after)
      except ValueError as error:
         print(error)
      except EOFError:
         return


if __name__ == "__main__":
   parser = argparse.ArgumentParser()
   parser.add_argument("folder", nargs="?", type=Path)
   parser.add_argument("--platform", choices=("Windows", "macOS"))
   parser.add_argument("--block", type=int, default=0)
   args = parser.parse_args()
   if args.folder:
      if not args.platform or args.block < 0:
         parser.error("Supply a platform and nonnegative block")
      prepare(args.folder, args.platform, args.block)
   else:
      review()
