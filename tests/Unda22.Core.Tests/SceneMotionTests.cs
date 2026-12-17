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
      var pulse = new PlaybackInfo { Position = 48000, MusicalEvent = 0xDD453C28 };
      SceneFrame bright = motion.Sample(pulse, 1920, 1080, false);
      Assert.Equal(1, bright.Seconds);
      Assert.Equal(1, bright.Pluck);
      Assert.Equal(1, bright.Lead);
      Assert.Equal(1, bright.Bass);
      Assert.True(bright.Arc > idle.Arc && bright.Harmonic > 0 && bright.Afterglow < bright.Arc);
      Assert.Equal(bright, motion.Sample(pulse, 1920, 1080, false));
      SceneFrame tail = motion.Sample(pulse with { Position = 58800, MusicalEvent = 0xCD000025 }, 1920, 1080, false);
      Assert.True(tail.Bass < 1 && tail.Pluck < 1 && tail.Lead < 1);
      SceneFrame still = motion.Sample(pulse, 1920, 1080, true);
      Assert.Equal(0, still.Bass + still.Seconds + still.Pluck + still.Lead);
   }
}
