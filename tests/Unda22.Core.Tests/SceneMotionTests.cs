/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core.Tests;

/// <summary>Verify the presentation clock without creating a device or a window.</summary>
public sealed class SceneMotionTests
{
   /// <summary>New notes brighten the scene. Held frames stay identical and reductions suppress fast motion.</summary>
   [Fact]
   public void UsesSubmittedMusicTime()
   {
      var motion = new SceneMotion();
      SceneFrame idle = motion.Sample(default, 1920, 1080, false);
      Assert.Equal(1920, idle.Width);
      Assert.Equal(1080, idle.Height);
      Assert.Equal(0, idle.Bass);
      var pulse = new PlaybackInfo { Position = 48001, MusicalEvent = 0xDD453C28 };
      SceneFrame bright = motion.Sample(pulse, 1920, 1080, false);
      Assert.Equal(48001 / 48000f, bright.Seconds);
      Assert.InRange(bright.Pluck, 0.999f, 1);
      Assert.InRange(bright.Lead, 0.999f, 1);
      Assert.InRange(bright.Bass, 0.999f, 1);
      Assert.True(bright.Arc > idle.Arc && bright.Harmonic > 0 && bright.Afterglow < bright.Arc);
      Assert.Equal(bright, motion.Sample(pulse, 1920, 1080, false));
      SceneFrame tail = motion.Sample(pulse with { Position = 58800, MusicalEvent = 0xCD000025 }, 1920, 1080, false);
      Assert.True(tail.Bass < 1 && tail.Pluck < 1 && tail.Lead < 1);
      SceneFrame still = motion.Sample(pulse, 1920, 1080, true);
      Assert.Equal(0, still.Bass + still.Seconds + still.Pluck + still.Lead);
   }



   /// <summary>Native EventHistory tags the final submitted frame. Exactly on a beat the event still belongs to the preceding sixteenth.</summary>
   [Theory]
   [InlineData(48000)]
   [InlineData(96000)]
   public void OnlyTheFirstFrameOfANewPulseCanRestartTheLight(uint rate)
   {
      var motion = new SceneMotion();
      var pulse = new PlaybackInfo { Position = rate, SourceRate = rate, MusicalEvent = 0xDD453C28 };
      Assert.Throws<ArgumentOutOfRangeException>(() => motion.SampleAt(pulse, rate - 1, 640, 360, false));
      SceneFrame end = motion.Sample(pulse, 640, 360, false);
      Assert.Equal(1, end.Seconds);
      Assert.Equal(MathF.Exp(-0.125f * 3), end.Pluck);
      Assert.Equal(MathF.Exp(-0.125f * 1.4f), end.Lead);
      Assert.Equal(MathF.Exp(-0.5f * 6), end.Bass);
      SceneFrame rest = motion.Sample(pulse with { Position = rate + 1, MusicalEvent = 0xDD000028 }, 640, 360, false);
      Assert.True(rest.Pluck < end.Pluck && rest.Lead < end.Lead);
      Assert.InRange(rest.Bass, 0.999f, 1);
      SceneFrame strike = motion.Sample(pulse with { Position = rate + rate / 8 + 1 }, 640, 360, false);
      Assert.InRange(strike.Pluck, 0.999f, 1);
      Assert.InRange(strike.Lead, 0.999f, 1);
      Assert.True(strike.Bass < rest.Bass);
   }
}
