/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;


namespace Unda22.Graphics;

/// <summary>Schedule only the newest visible frame. A fresh surface receives its own first draw.</summary>
internal sealed class ScenePass(SceneFeed feed, int width, int height, bool reduced)
{
   private readonly SceneMotion _motion = new();
   private ulong? _last;
   private int _style;
   private SceneFeed.PanelSize? _panel;



   /// <summary>The audio worker reports missed render deadlines independently of the graphics worker.</summary>
   internal ulong LateRenders { get; private set; }



   /// <summary>A failed presentation leaves the frame unacknowledged for a later restart.</summary>
   internal bool TryPresent(Action<SceneFrame> submit)
   {
      if(feed.Covered)
      {
         return false;
      }
      PlaybackInfo info = feed.Latest(out SpectrumLevels? bands, out Vector2? needles);
      int style = bands.HasValue ? 1 : needles.HasValue ? 2 : 0;
      SceneFeed.PanelSize? panel = feed.Panel;
      if(_last is { } previous && info.Position <= previous && style == _style && panel == _panel)
      {
         return false;
      }
      SceneFrame frame = _motion.Sample(info, width, height, reduced);
      if(bands is { } levels)
      {
         frame = frame with { Meter = Vector3.UnitX, Bands = levels };
      }
      else if(needles is { } channels)
      {
         frame = frame with { Meter = new Vector3(2, channels.X, channels.Y) };
      }
      submit(frame);
      feed.RecordDraw();
      _last = info.Position;
      _style = style;
      _panel = panel;
      LateRenders = info.LateRenders;
      return true;
   }
}
