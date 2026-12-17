/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Unda22.Core;


namespace Unda22.Graphics.Tests;

/// <summary>Exercise real stereo analysis at both synthesis clocks.</summary>
public sealed class SpectrumTests
{
   /// <summary>Verify the segmented glass, cap and high-level red zone using the shipped shader.</summary>
   [Fact]
   public void RendersSpectrum()
   {
      var feed = new SceneFeed();
      var pass = new ScenePass(feed, 960, 540, false);
      feed.Publish(new PlaybackInfo { Position = 1 }, default(SpectrumLevels));
      byte[] off = [];
      Assert.True(pass.TryPresent(frame => off = BlueHour.Capture(frame)));
      Assert.False(pass.TryPresent(_ => throw new InvalidOperationException("Paused meter drew a second frame.")));
      var meter = new SpectrumMeter(96000, true);
      var random = new Random(22);
      for(int i = 0; i < meter.Samples.Length; ++i)
      {
         meter.Samples[i] = (float)(random.NextDouble() - 0.5) * 0.9f + 0.5f * MathF.Sin(2 * MathF.PI * 88 * (i / 2) / 8192);
      }
      feed.Publish(new PlaybackInfo { Position = 96000 }, meter.Analyze(96000));
      byte[] active = [];
      Assert.True(pass.TryPresent(frame => active = BlueHour.Capture(frame)));
      int red = 0;
      int amber = 0;
      for(int i = 0; i < active.Length; i += 4)
      {
         if(active[i + 2] > 200 && off[i + 2] < 100)
         {
            if(active[i + 1] < 80)
            {
               ++red;
            }
            else
            {
               ++amber;
            }
         }
      }
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 } folder)
      {
         File.WriteAllBytes(Path.Combine(folder, "spectrum.bgra"), active);
      }
      Assert.True(amber > 30000 && red > 300, $"Amber {amber}, red {red}.");
   }



   /// <summary>Equal and opposite channels must not cancel. Each tone lands in its actual band.</summary>
   [Theory]
   [InlineData(48000, 5, 2)]
   [InlineData(96000, 5, 2)]
   [InlineData(48000, 88, 13)]
   [InlineData(96000, 88, 13)]
   [InlineData(48000, 1024, 22)]
   [InlineData(96000, 1024, 22)]
   public void FindsTones(uint rate, int bin, int band)
   {
      var meter = new SpectrumMeter(rate, false);
      int count = meter.Samples.Length / 2;
      for(int i = 0; i < count; ++i)
      {
         float tone = 0.1f * MathF.Sin(2 * MathF.PI * bin * i / count);
         meter.Samples[i * 2] = tone;
         meter.Samples[i * 2 + 1] = -tone;
      }
      SpectrumLevels first = meter.Analyze(rate);
      Assert.InRange(meter.Level(band), 0.6f, 0.95f);
      Assert.Equal(band, Enumerable.Range(0, 24).MaxBy(meter.Level));
      Assert.True(meter.Level(band < 12 ? 23 : 0) < 0.01f);
      meter.Samples.Clear();
      Assert.Equal(first, meter.Analyze(rate));
      meter.Analyze(rate + rate / 4);
      Assert.True(meter.Peak(band) > meter.Level(band));
      Assert.Equal(default, meter.Analyze(rate * 3));
   }
}
