/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;


namespace Unda22.Core.Tests;

/// <summary>Exercise real preferences in an isolated directory and simulated monitor layouts.</summary>
public sealed class SettingsTests
{
   /// <summary>The tray controller stays inside small work areas, including displays left of the primary.</summary>
   [Theory]
   [InlineData(-20, 1040, 1.25, 300, -460, 655, 450, 375)]
   [InlineData(-1920, 0, 1, 220, -1912, 8, 360, 220)]
   [InlineData(-980, 1080, 2, 540, -1340, 0, 720, 1040)]
   public void KeepsTrayControlsReachable(int x, int y, double scale, int height, int left, int top, int width, int pixels)
   {
      var work = new WindowBounds(-1920, 0, 1920, 1040);
      Assert.Equal(new WindowBounds(left, top, width, pixels), WindowBounds.AtTray(work, x, y, scale, height));
      var tiny = new WindowBounds(50, 50, 240, 160);
      Assert.Equal(tiny, WindowBounds.AtTray(tiny, x, y, scale, height));
   }



   /// <summary>Replace the same snapshot once more after a failed save. Never repeat a successful save.</summary>
   [Theory]
   [InlineData(0, true, 1)]
   [InlineData(1, true, 2)]
   [InlineData(2, false, 2)]
   public void BoundsPreferenceWrites(int failures, bool saved, int attempts)
   {
      var settings = new PlayerSettings { Volume = 0, CheckForUpdatesOnStartup = false };
      int calls = 0;
      Assert.Equal(saved, settings.TrySave(Replace));
      Assert.Equal(attempts, calls);

      ////////////////////////////////////////////////////////////////////////////
      // Change one stored value while preserving the rest of the test profile. //
      ////////////////////////////////////////////////////////////////////////////
      bool Replace(PlayerSettings snapshot)
      {
         Assert.Same(settings, snapshot);
         Assert.Equal(0, snapshot.Volume);
         Assert.False(snapshot.CheckForUpdatesOnStartup);
         return ++calls > failures;
      }
   }



   /// <summary>Recover from a corrupt document, invalid values and a removed display.</summary>
   [Fact]
   public void MaintainsSafePreferences()
   {
      DirectoryInfo temporary = Directory.CreateTempSubdirectory("unda22-");
      try
      {
         string path = Path.Combine(temporary.FullName, "settings.json");
         var store = new SettingsStore<PlayerSettings>(path, PlayerJsonContext.Default.PlayerSettings);
         Assert.Equal(20, store.Load().Volume);
         Assert.True(store.Load().CheckForUpdatesOnStartup);
         File.WriteAllText(path, "{");
         Assert.Null(store.Load().Bounds);
         var settings = new PlayerSettings { Volume = double.NaN, Bounds = new WindowBounds(int.MaxValue, 1, 100, 100) };
         Assert.True(settings.TrySave(store.Save));
         Assert.Null(store.Load().Bounds);
         Assert.Equal(20, store.Load().Volume);
         Assert.True(store.Load().CheckForUpdatesOnStartup);
         var saved = new WindowBounds(-1920, 350, 560, 450);
         settings.Volume = 0;
         settings.CheckForUpdatesOnStartup = true;
         settings.Bounds = saved;
         Assert.True(settings.TrySave(store.Save));
         Assert.Equal(0, store.Load().Volume);
         Assert.True(store.Load().CheckForUpdatesOnStartup);
         Assert.Equal(saved, store.Load().Bounds);
      }
      finally
      {
         temporary.Delete(recursive: true);
      }
   }



   /// <summary>Any compact size accepted by the window must survive a restart on the same display.</summary>
   [Theory]
   [InlineData(1.0, 340, 360)]
   [InlineData(1.25, 425, 450)]
   [InlineData(1.5, 555, 560)]
   [InlineData(2.0, 680, 720)]
   public void PreservesCompactBounds(double scale, int width, int height)
   {
      var saved = new WindowBounds(-1400, 80, width, height);
      var work = new WindowBounds(-1920, 0, 1920, 1040);
      Assert.Equal(saved, WindowBounds.Place(saved, work, scale));
   }



   /// <summary>Check mixed DPI, negative coordinates and work areas smaller than the default window.</summary>
   [Fact]
   public void PreservesVisibleNormalBounds()
   {
      var work = new WindowBounds(-1920, 0, 1920, 1040);
      Assert.Equal(new WindowBounds(-1240, 285, 560, 470), WindowBounds.Place(null, work, 1));
      Assert.Equal(new WindowBounds(-680, 320, 680, 720), WindowBounds.Place(new WindowBounds(5000, 900, 400, 400), work, 2));
      Assert.Equal(new WindowBounds(-1920, 0, 383, 405), WindowBounds.Place(new WindowBounds(-3000, -125, 250, 260), work, 1.125));
      var small = new WindowBounds(10, 10, 640, 480);
      Assert.Equal(small, WindowBounds.Place(null, small, 2));
   }
}
