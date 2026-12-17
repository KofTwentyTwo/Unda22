/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Derive continuous light and water motion from the latest submitted musical pulse.</summary>
public sealed class SceneMotion
{
   private ulong? _last;
   private float _arc;
   private float _harmonic;
   private float _afterglow;
   private float _pluck;
   private float _lead;



   /// <summary>Use music time for every envelope. Pause freezes motion and skipped frames simply age the tails.</summary>
   public SceneFrame Sample(PlaybackInfo info, int width, int height, bool reduced)
   {
      ulong position = info.Position;
      uint note = info.MusicalEvent;
      float energy = note == 0 ? 0.18f : (note >> 24) / 255f;
      float harmony = Math.Clamp(((note & 255) - 27f) / 14f, 0, 1);
      double rate = info.SourceRate == 96000 ? 96000 : 48000;
      double seconds = position / rate;
      float elapsed = _last is { } previous && previous <= position ? (float)((position - previous) / rate) : 60f;
      _last = position;
      _arc += (energy - _arc) * (1 - MathF.Exp(-elapsed / 3));
      _harmonic += (harmony - _harmonic) * (1 - MathF.Exp(-elapsed / 1.6f));
      _afterglow += (_arc - _afterglow) * (1 - MathF.Exp(-elapsed / 11));
      float pulseAge = (float)(seconds % 0.125);
      _pluck = Math.Max(_pluck * MathF.Exp(-elapsed * 3), (note & 0xff00) == 0 ? 0 : MathF.Exp(-pulseAge * 3));
      _lead = Math.Max(_lead * MathF.Exp(-elapsed * 1.4f), (note & 0xff0000) == 0 ? 0 : MathF.Exp(-pulseAge * 1.4f));
      float bass = note == 0 ? 0 : MathF.Exp(-6 * (float)(seconds % 0.5));
      return new SceneFrame(width, height, reduced ? 0 : (float)seconds, _arc, reduced ? 0 : bass, reduced ? 0 : _pluck, reduced ? 0 : _lead, _harmonic, _afterglow);
   }
}
