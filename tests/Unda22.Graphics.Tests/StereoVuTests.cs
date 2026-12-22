/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;


namespace Unda22.Graphics.Tests;

/// <summary>Calibrate the independent, time-based stereo movements against a reference sine.</summary>
public sealed class StereoVuTests
{
   /// <summary>Follow a step without depending on the UI sampling interval or canceling the channels.</summary>
   [Theory]
   [InlineData(48000, 25)]
   [InlineData(96000, 25)]
   [InlineData(96000, 10)]
   public void Response(uint rate, uint step)
   {
      var vu = new StereoVu(rate, false);
      Assert.Equal(Vector2.Zero, vu.Analyze(0));
      for(int i = 0; i < vu.Samples.Length / 2; ++i)
      {
         vu.Samples[2 * i] = 0.2f * MathF.Sin(2 * MathF.PI * 1000 * i / rate);
      }
      Vector2 reading = default;
      for(uint ms = step; ms <= 300; ms += step)
      {
         reading = vu.Analyze(rate * ms / 1000);
      }
      Assert.InRange(reading.X, 0.987f, 0.992f);
      Assert.Equal(0, reading.Y);
      vu.Samples.Clear();
      Assert.Equal(reading, vu.Analyze(rate * 3 / 10));
      for(uint ms = 300 + step; ms <= 650; ms += step)
      {
         reading = vu.Analyze(rate * ms / 1000);
      }
      Assert.InRange(reading.X, 0, 0.011f);
      for(int i = 1; i < vu.Samples.Length; i += 2)
      {
         vu.Samples[i] = -1;
      }
      reading = vu.Analyze(rate);
      Assert.Equal(1.42f, reading.Y);
      Assert.True(reading.X < 0.011f);
   }



   /// <summary>Swapping only the channel data must move the two individual needles.</summary>
   [Theory]
   [InlineData(1200, 520)]
   [InlineData(420, 620)]
   public void IndependentNeedles(int width, int height)
   {
      var vu = new StereoVu(96000, true);
      vu.Samples.Fill(0.12f);
      Vector2 level = vu.Analyze(96000);
      Assert.InRange(level.X, 0.9f, 1);
      Assert.Equal(level.X, level.Y);
      var feed = new SceneFeed();
      var pass = new ScenePass(feed, width, height, false);
      byte[] first = Draw(1, new Vector2(0.45f, 1.12f));
      byte[] second = Draw(2, new Vector2(1.12f, 0.45f));
      int left = 0;
      int right = 0;
      for(int i = 0; i < width * height; ++i)
      {
         if(Math.Abs(first[4 * i + 2] - second[4 * i + 2]) > 50)
         {
            if(width > height ? i % width < width / 2 : i < width * height / 2)
            {
               ++left;
            }
            else
            {
               ++right;
            }
         }
      }
      Assert.True(left > 125 && right > 125, $"Channel changes {left} / {right}");
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 } folder)
      {
         File.WriteAllBytes(Path.Combine(folder, FormattableString.Invariant($"vu-{width}.bgra")), first);
      }

      //////////////////////////////////////////////////////
      // Draw the meter with the selected channel levels. //
      //////////////////////////////////////////////////////
      byte[] Draw(ulong position, Vector2 channels)
      {
         feed.Publish(new PlaybackInfo { Position = position }, needles: channels);
         byte[] result = [];
         Assert.True(pass.TryPresent(frame => result = BlueHour.Capture(frame)));
         return result;
      }
   }
}
