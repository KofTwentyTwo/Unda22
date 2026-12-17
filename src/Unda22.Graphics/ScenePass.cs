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
   private SpectrumLevels _bars;
   private Vector2 _needles;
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
         frame = frame with { Meter = Vector3.UnitX, Bands = BlendBars(levels, Blend(info, style)) };
      }
      else if(needles is { } channels)
      {
         var shown = Vector2.Lerp(_needles, channels, Blend(info, style));
         frame = frame with { Meter = new Vector3(2, shown.X, shown.Y) };
      }
      submit(frame);
      feed.RecordDraw();
      _bars = frame.Bands;
      _needles = new Vector2(frame.Meter.Y, frame.Meter.Z);
      _last = info.Position;
      _style = style;
      _panel = panel;
      LateRenders = info.LateRenders;
      return true;
   }



   /// <summary>Settle toward the measured deflection with a 16 ms time constant, without overshoot or invented peaks.</summary>
   private float Blend(PlaybackInfo info, int style)
   {
      if(reduced || _last is not { } previous || style != _style || info.Position <= previous ||
         info.State != PlaybackState.Playing || info.Active == 0 || info.SourceRate == 0)
      {
         return 1;
      }
      float seconds = (info.Position - previous) / (float)info.SourceRate;
      return 1 - MathF.Exp(-seconds / 0.016f);
   }



   /// <summary>Blend the low-byte levels separately. Keep each peak marker on its measured high byte.</summary>
   private SpectrumLevels BlendBars(SpectrumLevels target, float amount)
   {
      if(amount >= 1)
      {
         return target;
      }
      return new SpectrumLevels(
         BlendGroup(_bars.Sub, target.Sub), BlendGroup(_bars.Bass, target.Bass),
         BlendGroup(_bars.LowMid, target.LowMid), BlendGroup(_bars.Mid, target.Mid),
         BlendGroup(_bars.HighMid, target.HighMid), BlendGroup(_bars.Treble, target.Treble));

      Vector4 BlendGroup(Vector4 from, Vector4 to)
      {
         Vector4 peaks = Vector4.Truncate(to / 256) * 256;
         Vector4 start = from - Vector4.Truncate(from / 256) * 256;
         return peaks + Vector4.Round(Vector4.Lerp(start, to - peaks, amount));
      }
   }
}
