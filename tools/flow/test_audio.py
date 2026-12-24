# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

import os
import subprocess
import unittest

import numpy as np

from audio import OUT, envelope, loudness, match, render, tones


class StudyTests(unittest.TestCase):
   def test_calibration(self):
      for rate in (48000, 96000):
         t = np.arange(rate * 2) / rate
         silence = envelope(t * 0, rate)
         self.assertTrue(all(v == {"depth": 0, "phase_rad": None} for v in silence.values()))
         carrier = np.sin(2 * np.pi * 1000 * t)
         am = carrier * (1 + 0.05 * np.sin(2 * np.pi * 8 * t))
         result = envelope(np.column_stack((am, -am)), rate)
         self.assertAlmostEqual(result["8.000000"]["depth"], 0.05, delta=0.0002)
         self.assertAlmostEqual(result["8.000000"]["phase_rad"], -np.pi / 2 + np.pi * 8 / 200,
                                delta=0.002)
         train = np.zeros_like(t)
         train[::rate // 4] = 1
         result = envelope(train, rate)
         self.assertAlmostEqual(result["4.000000"]["depth"], 2)
         self.assertLess(result["4.500000"]["depth"], 1e-10)

   def test_physical_beats_and_sidebands(self):
      for kind, expected in (("ears", [{400}, {440}]), ("physical", [{400, 440}] * 2),
                             ("am", [{380, 420, 460}] * 2)):
         magnitude = abs(np.fft.rfft(tones(kind, 48000), axis=0))
         self.assertEqual([set(np.flatnonzero(channel > 1e-6)) for channel in magnitude.T],
                          expected)

   def test_reference_repeat_and_pad_only(self):
      for rate in (48000, 96000):
         def take(name, bus="mix", **kwargs):
            return render(name, rate, 22, 1, bus, **kwargs)[0]
         original = take("control", original=True)
         np.testing.assert_array_equal(original, take("control"))
         np.testing.assert_array_equal(original, take("am16", bypass=0))
         pad = take("control", "pad")
         for hz in (8, 16):
            name = f"am{hz}"
            changed = take(name, "pad", bypass=rate)
            time = np.arange(rate // 4, rate) / rate
            gain = 1 + 0.05 * np.sin(2 * np.pi * hz * time)
            np.testing.assert_allclose(changed[rate // 4:rate], pad[rate // 4:rate] * gain[:, None],
                                       atol=2e-8)
            np.testing.assert_array_equal(changed[rate:], pad[rate:])
            self.assertGreater(np.max(abs(changed - pad)), 0)
         for bus in ("kick", "bass", "drums", "melody"):
            np.testing.assert_array_equal(take("control", bus), take("am8", bus))

   def test_tempo_accent_and_tuning(self):
      for bpm in (112, 128):
         kick = render(str(bpm), 48000, 508, 1, "kick")[0]
         self.assertEqual(len(kick), 48000 * 240 // bpm)
         for beat in range(4):
            start = 48000 * 60 * beat // bpm
            np.testing.assert_array_equal(kick[:100], kick[start:start + 100])
      for bus in ("kick", "bass", "drums"):
         baseline = render("control", 48000, 2026, 1, bus)[0]
         for variant, affected in (("sparse", "drums"), ("432", "bass")):
            other = render(variant, 48000, 2026, 1, bus)[0]
            self.assertEqual(np.array_equal(baseline, other), bus != affected)

   def test_levels(self):
      for rate in (48000, 96000):
         levels = []
         for variant in ("control", "am8", "am16"):
            audio, _ = render(variant, rate, 22, 1)
            lu, peak = loudness(match(audio, rate), rate)
            self.assertLessEqual(peak, -1)
            levels.append(lu)
         self.assertLessEqual(max(levels) - min(levels), 0.2)

   def test_cues(self):
      subprocess.run([OUT / ("study.exe" if os.name == "nt" else "study"), "check"], check=True)

   def test_invalid(self):
      for params in (("bad", 48000, 22, 1), ("control", 44100, 22, 1),
                     ("am8", 48000, -1, 1), ("trade", 96000, 22, 129)):
         with self.assertRaises(ValueError):
            render(*params)


if __name__ == "__main__":
   unittest.main()
