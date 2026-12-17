/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Unda22.Core;


namespace Unda22.Graphics;

/// <summary>Schedule only the newest visible frame. A fresh surface receives its own first draw.</summary>
internal sealed class ScenePass(SceneFeed feed, int width, int height, bool reduced)
{
   private readonly SceneMotion _motion = new();
   private ulong? _last;



   /// <summary>The audio worker reports missed render deadlines independently of the graphics worker.</summary>
   internal ulong LateRenders { get; private set; }



   /// <summary>A failed presentation leaves the frame unacknowledged for a later restart.</summary>
   internal bool TryPresent(Action<SceneFrame> submit)
   {
      if(feed.Covered)
      {
         return false;
      }
      PlaybackInfo info = feed.Latest(out SpectrumLevels? bands);
      if(_last is { } previous && info.Position <= previous)
      {
         return false;
      }
      SceneFrame frame = _motion.Sample(info, width, height, reduced);
      if(bands is { } levels)
      {
         frame = frame with { Meter = System.Numerics.Vector3.UnitX, Bands = levels };
      }
      submit(frame);
      feed.RecordDraw();
      _last = info.Position;
      LateRenders = info.LateRenders;
      return true;
   }
}
