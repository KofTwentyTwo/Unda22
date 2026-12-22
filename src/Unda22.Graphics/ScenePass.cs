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
   /// <summary>Carry visual envelopes across frames.</summary>
   private readonly SceneMotion _motion = new();



   /// <summary>Previous frame state used for interpolation.</summary>
   private ulong? _last;



   /// <summary>Track the last submitted musical position.</summary>
   private ulong _submitted;



   /// <summary>Scene selected for this pass.</summary>
   private int _style;



   /// <summary>Smoothed spectrum values for the shader.</summary>
   private SpectrumLevels _bars;



   /// <summary>Current stereo meter deflections.</summary>
   private Vector2 _needles;



   /// <summary>Panel dimensions used for the current render.</summary>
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
      (PlaybackInfo info, ulong position, SpectrumLevels? bands, Vector2? needles) = feed.Latest();
      int style = bands.HasValue ? 1 : needles.HasValue ? 2 : 0;
      SceneFeed.PanelSize? panel = feed.Panel;
      if(_last is { } previous && position <= previous)
      {
         // A newly confirmed note may land just behind the projected clock. Apply it once without rewinding the picture.
         bool confirmed = !reduced && style == 0 && info.MusicalEvent != 0 && info.Position > _submitted;
         if(!confirmed && style == _style && panel == _panel)
         {
            return false;
         }
         position = previous;
      }
      SceneFrame frame = _motion.SampleAt(info, position, width, height, reduced);
      if(bands is { } levels)
      {
         frame = frame with { Meter = Vector3.UnitX, Bands = BlendBars(levels, Blend(info, position, style)) };
      }
      else if(needles is { } channels)
      {
         var shown = Vector2.Lerp(_needles, channels, Blend(info, position, style));
         frame = frame with { Meter = new Vector3(2, shown.X, shown.Y) };
      }
      submit(frame);
      feed.RecordDraw();
      _bars = frame.Bands;
      _needles = new Vector2(frame.Meter.Y, frame.Meter.Z);
      _last = position;
      _submitted = info.Position;
      _style = style;
      _panel = panel;
      LateRenders = info.LateRenders;
      return true;
   }



   /// <summary>Settle toward the measured deflection with a 16 ms time constant, without overshoot or invented peaks.</summary>
   private float Blend(PlaybackInfo info, ulong position, int style)
   {
      if(reduced || _last is not { } previous || style != _style || position <= previous ||
         info.State != PlaybackState.Playing || info.Active == 0 || info.SourceRate == 0)
      {
         return 1;
      }
      float seconds = (position - previous) / (float)info.SourceRate;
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

      ///////////////////////////////////////////////////////////////////////////
      // Interpolate four bands together before uploading the scene constants. //
      ///////////////////////////////////////////////////////////////////////////
      Vector4 BlendGroup(Vector4 from, Vector4 to)
      {
         Vector4 peaks = Vector4.Truncate(to / 256) * 256;
         Vector4 start = from - Vector4.Truncate(from / 256) * 256;
         return peaks + Vector4.Round(Vector4.Lerp(start, to - peaks, amount));
      }
   }
}
