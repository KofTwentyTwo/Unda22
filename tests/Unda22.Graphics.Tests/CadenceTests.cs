/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;
using Xunit.Abstractions;


namespace Unda22.Graphics.Tests;

/// <summary>Replay delayed player updates against the real presentation pass without scheduler noise.</summary>
public sealed class CadenceTests(ITestOutputHelper output)
{
   /// <summary>Advance render time deterministically without sleeping.</summary>
   private sealed class Clock : TimeProvider
   {
      /// <summary>Advance the fake clock in controlled steps.</summary>
      internal long Ticks { get; set; }



      /// <summary>Declare the time base used by the scheduler.</summary>
      public override long TimestampFrequency => 1000000;



      /// <summary>Return the test clock in the scheduler time domain.</summary>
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



   /// <summary>A late poll can carry an old event across both a sixteenth and a beat. Only newly submitted music can light them again.</summary>
   [Theory]
   [InlineData(48000, 0)]
   [InlineData(48000, 1)]
   [InlineData(96000, 0)]
   [InlineData(96000, 1)]
   public void EclipseAgesTheLastNoteUntilAnotherIsSubmitted(uint rate, uint lag)
   {
      var clock = new Clock();
      var feed = new SceneFeed { Clock = clock };
      var pass = new ScenePass(feed, 640, 360, false);
      PlaybackInfo note = Playing(rate) with { Position = rate * 19 / 40, MusicalEvent = 0xDD453C28 };
      feed.Publish(note);
      SceneFrame first = default;
      Assert.True(pass.TryPresent(frame => first = frame));
      clock.Ticks += 125000;
      SceneFrame late = default;
      Assert.True(pass.TryPresent(frame => late = frame));
      Assert.Equal(0.6f, late.Seconds);
      Assert.InRange(late.Pluck, 0.508f, 0.510f);
      Assert.InRange(late.Lead, 0.729f, 0.731f);
      Assert.InRange(late.Bass, 0.027f, 0.028f);
      Assert.True(late.Pluck < first.Pluck && late.Lead < first.Lead && late.Bass < first.Bass);
      clock.Ticks += 25000;
      Assert.False(pass.TryPresent(_ => Assert.Fail("Prediction exceeded one sixteenth.")));

      // The packet confirming the next attack catches up with the prediction or trails it by one frame.
      feed.Publish(note with { Position = rate * 3 / 5 - lag });
      SceneFrame next = default;
      Assert.True(pass.TryPresent(frame => next = frame));
      Assert.False(pass.TryPresent(_ => Assert.Fail("The same packet triggered another draw.")));
      Assert.Equal(late.Seconds, next.Seconds);
      Assert.True(next.Pluck > late.Pluck && next.Lead > late.Lead && next.Bass > late.Bass);
      byte[] fading = BlueHour.Capture(late);
      byte[] struck = BlueHour.Capture(next);
      int changed = 0;
      for(int index = 0; index < fading.Length; index += 4)
      {
         int delta = Math.Abs(fading[index] - struck[index]) + Math.Abs(fading[index + 1] - struck[index + 1]) + Math.Abs(fading[index + 2] - struck[index + 2]);
         if(delta >= 24)
         {
            ++changed;
         }
      }
      Assert.True(changed > 1000, $"Only {changed} pixels distinguished a confirmed note from the previous tail.");
      output.WriteLine($"Eclipse at {rate} Hz, {lag} frames behind the display, {changed} pixels changed at the same time.");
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



   /// <summary>Construct a submitted position for an active stream.</summary>
   private static PlaybackInfo Playing(uint rate) => new()
   {
      Active = 1,
      State = PlaybackState.Playing,
      SourceRate = rate,
      BufferedFrames = rate,
   };
}
