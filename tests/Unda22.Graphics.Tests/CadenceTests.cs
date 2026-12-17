/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;


namespace Unda22.Graphics.Tests;

/// <summary>Replay delayed player updates against the real presentation pass without scheduler noise.</summary>
public sealed class CadenceTests
{
   private sealed class Clock : TimeProvider
   {
      internal long Ticks { get; set; }



      public override long TimestampFrequency => 1000000;



      public override long GetTimestamp() => Ticks;
   }



   /// <summary>Alternate ordinary 27 ms updates with the 132 ms gaps observed during a build.</summary>
   [Theory]
   [InlineData(48000, false)]
   [InlineData(96000, true)]
   public void DrawsThroughLatePlayerUpdates(uint rate, bool vu)
   {
      var clock = new Clock();
      var feed = new SceneFeed { Clock = clock };
      var pass = new ScenePass(feed, 810, 350, false);
      long next = 0;
      int polls = 0;
      for(int tick = 0; tick < 270; ++tick)
      {
         long deadline = tick * clock.TimestampFrequency / 60;
         if(next <= deadline)
         {
            clock.Ticks = next;
            PlaybackInfo info = Playing(rate) with { Position = (ulong)(next * rate / clock.TimestampFrequency) };
            if(vu)
            {
               feed.Publish(info, needles: new Vector2(0.2f, 0.9f));
            }
            else
            {
               feed.Publish(info, default(SpectrumLevels));
            }
            next += ++polls % 8 == 0 ? 132000 : 27000;
         }
         clock.Ticks = deadline;
         pass.TryPresent(_ => { });
      }
      Assert.InRange(feed.Draws, 243, 270);
   }



   /// <summary>The estimate must stop at a short queue, at a stalled source, and on pause or loss.</summary>
   [Theory]
   [InlineData(48000)]
   [InlineData(96000)]
   public void NeverOutrunsBufferedMusic(uint rate)
   {
      var clock = new Clock();
      var feed = new SceneFeed { Clock = clock };
      PlaybackInfo info = Playing(rate);
      feed.Publish(info);
      clock.Ticks += clock.TimestampFrequency;
      Assert.Equal(rate / 8, feed.Latest().Position);
      feed.Publish(info with { BufferedFrames = 100 });
      clock.Ticks += clock.TimestampFrequency;
      Assert.Equal(100UL, feed.Latest().Position);
      feed.Publish(info with { BufferedFrames = 0 });
      clock.Ticks += clock.TimestampFrequency;
      Assert.Equal(0UL, feed.Latest().Position);
      feed.Publish(info with { State = PlaybackState.Paused });
      clock.Ticks += clock.TimestampFrequency;
      Assert.Equal(0UL, feed.Latest().Position);
      feed.Publish(info with { Active = 0 });
      clock.Ticks += clock.TimestampFrequency;
      Assert.Equal(0UL, feed.Latest().Position);
   }



   /// <summary>Move both needles and segmented bars between real readings without blending packed peak bits.</summary>
   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public void MetersSettleOnMeasuredValues(bool vu)
   {
      var clock = new Clock();
      var feed = new SceneFeed { Clock = clock };
      var pass = new ScenePass(feed, 810, 350, false);
      PlaybackInfo info = Playing(48000);
      var first = new Vector2(0.1f, 1.1f);
      var second = new Vector2(1.1f, 0.1f);
      var levels = new SpectrumLevels { Sub = new Vector4(180 + 230 * 256), Treble = new Vector4(60 + 180 * 256) };
      var target = new SpectrumLevels { Sub = new Vector4(20 + 210 * 256), Treble = new Vector4(220 + 240 * 256) };
      feed.Publish(info, vu ? null : levels, vu ? first : null);
      Assert.True(pass.TryPresent(_ => { }));
      clock.Ticks += 16000;
      feed.Publish(info with { Position = 768 }, vu ? null : target, vu ? second : null);
      SceneFrame early = default;
      Assert.True(pass.TryPresent(frame => early = frame));
      clock.Ticks += 16000;
      SceneFrame later = default;
      Assert.True(pass.TryPresent(frame => later = frame));
      if(vu)
      {
         Assert.True(first.X < early.Meter.Y && early.Meter.Y < later.Meter.Y && later.Meter.Y <= second.X);
         Assert.True(first.Y > early.Meter.Z && early.Meter.Z > later.Meter.Z && later.Meter.Z >= second.Y);
      }
      else
      {
         Assert.True(levels.Sub.X > early.Bands.Sub.X && early.Bands.Sub.X > later.Bands.Sub.X && later.Bands.Sub.X >= target.Sub.X);
         Assert.True(levels.Treble.X < early.Bands.Treble.X && early.Bands.Treble.X < later.Bands.Treble.X && later.Bands.Treble.X <= target.Treble.X);
         Assert.Equal(210, (int)later.Bands.Sub.X >> 8);
         Assert.Equal(240, (int)later.Bands.Treble.X >> 8);
         Assert.InRange((int)later.Bands.Sub.X & 255, 21, 179);
         Assert.InRange((int)later.Bands.Treble.X & 255, 61, 219);
      }
      byte[] before = BlueHour.Capture(early);
      byte[] after = BlueHour.Capture(later);
      int changed = 0;
      for(int pixel = 0; pixel < before.Length; pixel += 4)
      {
         if(Math.Abs(before[pixel + 2] - after[pixel + 2]) > 25)
         {
            ++changed;
         }
      }
      Assert.True(changed > 125, $"Only {changed} pixels changed between meter updates.");
      clock.Ticks += clock.TimestampFrequency;
      Assert.True(pass.TryPresent(_ => { }));
      clock.Ticks += clock.TimestampFrequency;
      Assert.False(pass.TryPresent(_ => Assert.Fail("A stalled feed must stop drawing.")));
   }



   /// <summary>Reduced motion, paused frames and a live style switch use the actual meter values immediately.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public void SkipsSmoothingForStillScenes(bool reduced)
   {
      var feed = new SceneFeed { Clock = new Clock() };
      var pass = new ScenePass(feed, 810, 350, reduced);
      PlaybackInfo info = Playing(48000);
      feed.Publish(info);
      Assert.True(pass.TryPresent(_ => { }));
      feed.Publish(info, needles: Vector2.One);
      Assert.True(pass.TryPresent(frame => Assert.Equal(new Vector3(2, 1, 1), frame.Meter)));
      feed.Publish(info with { Position = 480, State = reduced ? PlaybackState.Playing : PlaybackState.Paused }, needles: Vector2.Zero);
      Assert.True(pass.TryPresent(frame => Assert.Equal(new Vector3(2, 0, 0), frame.Meter)));
      Assert.False(pass.TryPresent(_ => Assert.Fail("Still meter drew twice.")));
   }



   private static PlaybackInfo Playing(uint rate) => new()
   {
      Active = 1,
      State = PlaybackState.Playing,
      SourceRate = rate,
      BufferedFrames = rate,
   };
}
