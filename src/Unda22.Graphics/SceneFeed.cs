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
   private sealed record Sample(PlaybackInfo Info, long Time, SpectrumLevels? Bands, Vector2? Needles);

   internal sealed record PanelSize(float Width, float Height)
   {
      /// <summary>Map physical back-buffer pixels to the panel's effective XAML size exactly once.</summary>
      internal Matrix3x2 Transform(int width, int height) => Matrix3x2.CreateScale(Width / width, Height / height);
   }

   private PanelSize? _panel;
   private Sample? _current;
   private long _draws;
   private bool _covered;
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



   /// <summary>Keep motion within queued music and at most one sixteenth note at 120 BPM.</summary>
   internal PlaybackInfo Latest() => Latest(out _, out _);



   internal PlaybackInfo Latest(out SpectrumLevels? bands, out Vector2? needles)
   {
      Sample? sample = Volatile.Read(ref _current);
      bands = sample?.Bands;
      needles = sample?.Needles;
      if(sample is null)
      {
         return default;
      }
      PlaybackInfo info = sample.Info;
      if(info.Active == 0 || info.State != PlaybackState.Playing)
      {
         return info;
      }
      double age = Math.Min(0.125, Clock.GetElapsedTime(sample.Time).TotalSeconds);
      uint advance = Math.Min(info.BufferedFrames, (uint)(age * info.SourceRate));
      return info with { Position = info.Position + advance };
   }
}
