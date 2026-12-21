/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;


namespace Unda22.Graphics;

/// <summary>One latest snapshot. The presentation thread never receives a pointer to an audio object.</summary>
public sealed class SceneFeed
{
   /// <summary>Pair submitted playback data with the meter readings for this frame.</summary>
   private sealed record Sample(PlaybackInfo Info, long Time, SpectrumLevels? Bands, Vector2? Needles);



   /// <summary>Keep the two panel dimensions together during a resize.</summary>
   internal sealed record PanelSize(float Width, float Height)
   {
      /// <summary>Map physical back-buffer pixels to the panel's effective XAML size exactly once.</summary>
      internal Matrix3x2 Transform(int width, int height) => Matrix3x2.CreateScale(Width / width, Height / height);
   }



   /// <summary>Latest panel dimensions published by the UI.</summary>
   private PanelSize? _panel;



   /// <summary>Single replaceable sample for the presentation thread.</summary>
   private Sample? _current;



   /// <summary>Count completed draws independently of audio progress.</summary>
   private long _draws;



   /// <summary>Suppress rendering while the panel is obscured.</summary>
   private bool _covered;



   /// <summary>Current frame budget selected by the renderer.</summary>
   private int _targetRate;



   /// <summary>Use one monotonic clock for both the publisher and the presentation worker.</summary>
   internal TimeProvider Clock { get; init; } = TimeProvider.System;



   /// <summary>Keep XAML's effective size separate from the physical buffer, including during a live resize.</summary>
   public void FitPanel(double width, double height)
   {
      ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
      ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
      if(Panel is not { } current || current.Width != (float)width || current.Height != (float)height)
      {
         Volatile.Write(ref _panel, new PanelSize((float)width, (float)height));
      }
   }



   /// <summary>Read both dimensions from one published size.</summary>
   internal PanelSize? Panel => Volatile.Read(ref _panel);



   /// <summary>Report the worker's active presentation budget independently of monitor refresh.</summary>
   public int TargetRate
   {
      get => Volatile.Read(ref _targetRate);
      internal set => Volatile.Write(ref _targetRate, value);
   }



   /// <summary>Stop new submissions while other windows obscure the whole display.</summary>
   public bool Covered
   {
      get => Volatile.Read(ref _covered);
      set => Volatile.Write(ref _covered, value);
   }



   /// <summary>Publish from the UI owner. New information always supersedes stale frames.</summary>
   public void Publish(PlaybackInfo info, SpectrumLevels? bands = null, Vector2? needles = null) =>
      Volatile.Write(ref _current, new Sample(info, Clock.GetTimestamp(), bands, needles));



   /// <summary>Count frames submitted to the swap chain for visibility and performance checks.</summary>
   public long Draws => Interlocked.Read(ref _draws);



   /// <summary>Called by the graphics worker after a successful present.</summary>
   internal void RecordDraw() => Interlocked.Increment(ref _draws);



   /// <summary>Advance the picture by at most one buffered sixteenth. The event still belongs to the original submitted position.</summary>
   internal (PlaybackInfo Submitted, ulong Position, SpectrumLevels? Bands, Vector2? Needles) Latest()
   {
      Sample? sample = Volatile.Read(ref _current);
      if(sample is null)
      {
         return default;
      }
      PlaybackInfo info = sample.Info;
      uint advance = 0;
      if(info.Active != 0 && info.State == PlaybackState.Playing)
      {
         double age = Math.Min(0.125, Clock.GetElapsedTime(sample.Time).TotalSeconds);
         advance = Math.Min(info.BufferedFrames, (uint)(age * info.SourceRate));
      }
      return (info, info.Position + advance, sample.Bands, sample.Needles);
   }
}
