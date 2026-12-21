/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Derive continuous light and water motion from the latest submitted musical pulse.</summary>
public sealed class SceneMotion
{
   /// <summary>Last submitted position used to age visual envelopes.</summary>
   private ulong? _last;



   /// <summary>Slow movement of the eclipse over the set.</summary>
   private float _arc;



   /// <summary>Harmonic movement derived from the current bass.</summary>
   private float _harmonic;



   /// <summary>Light retained between successive accents.</summary>
   private float _afterglow;



   /// <summary>Envelope for the short foreground figure.</summary>
   private float _pluck;



   /// <summary>Envelope for the sustained answer.</summary>
   private float _lead;



   /// <summary>Use music time for every envelope. Pause freezes motion and skipped frames simply age the tails.</summary>
   public SceneFrame Sample(PlaybackInfo info, int width, int height, bool reduced) =>
      SampleAt(info, info.Position, width, height, reduced);



   /// <summary>Continue motion between player updates without inferring new attacks from the presentation clock.</summary>
   public SceneFrame SampleAt(PlaybackInfo info, ulong position, int width, int height, bool reduced)
   {
      ArgumentOutOfRangeException.ThrowIfLessThan(position, info.Position);
      uint note = info.MusicalEvent;
      float energy = note == 0 ? 0.18f : (note >> 24) / 255f;
      float harmony = Math.Clamp(((note & 255) - 27f) / 14f, 0, 1);
      uint rate = info.SourceRate == 96000 ? 96000u : 48000u;
      double seconds = position / (double)rate;
      float elapsed = _last is { } previous && previous <= position ? (position - previous) / (float)rate : 60f;
      _last = position;
      _arc += (energy - _arc) * (1 - MathF.Exp(-elapsed / 3));
      _harmonic += (harmony - _harmonic) * (1 - MathF.Exp(-elapsed / 1.6f));
      _afterglow += (_arc - _afterglow) * (1 - MathF.Exp(-elapsed / 11));
      // EventHistory tags the final frame in the packet. Position is the exclusive end.
      ulong lastFrame = info.Position == 0 ? 0 : info.Position - 1;
      float pulseAge = AgeSinceAttack(lastFrame, position, rate / 8, rate);
      _pluck = Math.Max(_pluck * MathF.Exp(-elapsed * 3), (note & 0xff00) == 0 ? 0 : MathF.Exp(-pulseAge * 3));
      _lead = Math.Max(_lead * MathF.Exp(-elapsed * 1.4f), (note & 0xff0000) == 0 ? 0 : MathF.Exp(-pulseAge * 1.4f));
      float bass = note == 0 ? 0 : MathF.Exp(-6 * AgeSinceAttack(lastFrame, position, rate / 2, rate));
      return new SceneFrame(width, height, reduced ? 0 : (float)seconds, _arc, reduced ? 0 : bass, reduced ? 0 : _pluck, reduced ? 0 : _lead, _harmonic, _afterglow);
   }



   /// <summary>Align the submitted event to the start of its sixteenth or beat before aging it to the displayed frame.</summary>
   private static float AgeSinceAttack(ulong lastFrame, ulong position, uint duration, uint rate)
   {
      ulong start = lastFrame - lastFrame % duration;
      return (position - start) / (float)rate;
   }
}
