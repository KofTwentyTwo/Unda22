# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

from collections import Counter
import csv
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from session import CHOICES, Settings, Studio, orders, prepare, review


class SessionTests(unittest.TestCase):
   def test_positions_and_predecessors(self):
      for n in range(2, 9):
         rows = orders(list(range(n)))
         for position in zip(*rows):
            self.assertEqual(len(set(position)), n)
            self.assertEqual(len(set(Counter(position).values())), 1)
         pairs = Counter(pair for row in rows for pair in zip(row, row[1:]))
         self.assertEqual(len(pairs), n * (n - 1))
         self.assertEqual(len(set(pairs.values())), 1)

   def test_sheets(self):
      with TemporaryDirectory() as folder:
         root = Path(folder)
         report = dict(bus="mix", group="pulse", clips=dict(A="control", B="am8", C="am16"))
         (root / "key.json").write_text(json.dumps(report))
         for platform in ("Windows", "macOS"):
            prepare(root, platform, 1)
            with (root / f"{platform}-1/work.csv").open() as stream:
               rows = list(csv.DictReader(stream))
            self.assertEqual(len(rows), 10)
            self.assertEqual(Counter(r["condition"] for r in rows),
                             dict.fromkeys(["A", "B", "C", "silence", "preferred instrumental"], 2))
            self.assertTrue(all(not r["errors"] and not r["correctness"] for r in rows))
            with self.assertRaises(FileExistsError):
               prepare(root, platform, 1)

   def test_review_paths(self):
      for choice in CHOICES:
         for source in ("manual", "suggestion"):
            studio = Studio()
            before, after = studio.preview(choice, source)
            self.assertEqual(studio.current, before)
            studio.apply()
            self.assertEqual(studio.current, after)
            studio.undo()
            self.assertEqual(studio.current, Settings())
      studio.preview("Move on")
      with self.assertRaises(ValueError):
         studio.preview("Set 40 Hz", "suggestion")
      with self.assertRaises(ValueError):
         studio.apply()

   def test_no_session_io(self):
      with patch("builtins.open", side_effect=AssertionError), \
           patch("socket.socket", side_effect=AssertionError), \
           patch("builtins.print") as output, \
           patch("builtins.input", side_effect=["pause", "silence", "? Deep Focus", "apply",
                                                "Stay here", "cancel", "undo", "quit"]):
         review()
         self.assertEqual(output.call_args.args, (Settings(), "paused", True, "silent", True))
         self.assertEqual(Studio().current, Settings())


if __name__ == "__main__":
   unittest.main()
