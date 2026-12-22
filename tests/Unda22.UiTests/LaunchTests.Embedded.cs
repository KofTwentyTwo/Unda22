/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Drawing;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;


namespace Unda22.UiTests;

/// <summary>Verify the embedded scene in the final desktop image.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Resize the paused player without resetting the active visual.</summary>
   [Fact]
   // Use the interactive display suite. Composition also runs on hosts without a player.
   [Trait("Category", "FullScreen")]
   public void FitsEmbeddedMeters()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-scene-");
      try
      {
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         RunQuietPlayer(IsolatedLaunch(exe, profile), version, Distribution.Identity(version).DisplayName, InspectEmbeddedMeters);
         Assert.Equal(0, CountEvents(file, "Transport · Starting"));
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Check both instruments before and after resizing the same player.</summary>
   private void InspectEmbeddedMeters(Window window)
   {
      using var automation = new UIA3Automation();
      using var process = Application.Attach(window.Properties.ProcessId.Value);
      Button visuals = Find(window, "Visuals").AsButton();
      CheckPair("default", resized: false);
      SetState(WindowVisualState.Maximized);
      CheckPair("maximized");
      Rectangle work = window.BoundingRectangle;
      SetState(WindowVisualState.Normal);
      window.Patterns.Transform.Pattern.Move(work.Left + 24, work.Top + 24);
      Resize(420, Math.Min(1050, work.Height - 48));
      Resize(Math.Min(1380, work.Width - 48), Math.Min(540, work.Height - 48));
      Choose(process, automation, visuals, "Off");
      ExpectVisual(visuals, null);

      // Use the actual maximized window to keep subsequent resizes on the same monitor.
      void SetState(WindowVisualState state)
      {
         window.Patterns.Window.Pattern.SetWindowVisualState(state);
         Assert.True(Retry.WhileFalse(() => window.Patterns.Window.Pattern.WindowVisualState.Value == state,
            TimeSpan.FromSeconds(3)).Success);
      }

      // Wait for the native window to change size before inspecting its contents.
      void Resize(int width, int height)
      {
         Size original = window.BoundingRectangle.Size;
         window.Patterns.Transform.Pattern.Resize(width, height);
         Assert.True(Retry.WhileFalse(() => window.BoundingRectangle.Size != original, TimeSpan.FromSeconds(3)).Success);
         CheckPair($"{width} × {height}");
      }

      // Keep both instruments on the same surface and verify a real switch without Off.
      void CheckPair(string layout, bool resized = true)
      {
         if(resized)
         {
            CheckArtwork(window, layout, HasMeterFaces);
         }
         Choose(process, automation, visuals, "Spectrum");
         ExpectVisual(visuals, "Hi-Fi Spectrum · In player");
         Size grid = CheckArtwork(window, layout, HasSpectrumGrid);
         Choose(process, automation, visuals, "StereoVu");
         ExpectVisual(visuals, "Stereo VU · In player");
         Assert.Equal(grid, CheckArtwork(window, layout, HasMeterFaces));
      }
   }



   /// <summary>Sample only the viewport of the isolated player at its physical monitor scale.</summary>
   private Size CheckArtwork(Window window, string layout, Func<Bitmap, bool> matches)
   {
      AutomationElement viewport = Find(window, "Viewport");
      const int PerMonitorAwareV2 = -4;
      nint previous = WindowsLifecycle.SetThreadDpiAwarenessContext(PerMonitorAwareV2);
      Assert.NotEqual(0, previous);
      try
      {
         Rectangle panel = default;
         bool found = Retry.WhileFalse(() =>
         {
            Rectangle bounds = viewport.BoundingRectangle;
            if(viewport.IsOffscreen || bounds.Width < 100 || bounds.Height < 90 || !window.BoundingRectangle.Contains(bounds))
            {
               return false;
            }
            using CaptureImage capture = Capture.Rectangle(bounds);
            Bitmap image = capture.Bitmap;
            Rectangle last = panel;
            panel = FindArtwork(image);
            // Ignore in-flight maximize and flyout animations.
            if(panel != last || panel.Width < 100 || panel.Height < 80)
            {
               return false;
            }
            using Bitmap artwork = image.Clone(panel, image.PixelFormat);
            return matches(artwork);
         }, TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(150)).Success;
         uint dpi = WindowsLifecycle.GetDpiForWindow(window.Properties.NativeWindowHandle.Value);
         output.WriteLine($"Checking {layout} {matches.Method.Name} at {dpi} DPI, viewport {viewport.BoundingRectangle.Size}, panel {panel.Size}");
         Assert.True(found, $"Missing {matches.Method.Name} at {layout}");
         return panel.Size;
      }
      finally
      {
         Assert.NotEqual(0, WindowsLifecycle.SetThreadDpiAwarenessContext(previous));
      }
   }



   /// <summary>Follow the solid player margin to the first panel, clear of its rounded corners.</summary>
   private static Rectangle FindArtwork(Bitmap image)
   {
      int x = image.Width / 4;
      Color margin = image.GetPixel(3, 3);
      int top = 0;
      while(top < image.Height && image.GetPixel(x, top) == margin)
      {
         top++;
      }
      if(top + 40 >= image.Height)
      {
         return Rectangle.Empty;
      }
      int bottom = top + 40;
      while(bottom < image.Height && image.GetPixel(x, bottom) != margin)
      {
         bottom++;
      }
      int left = x;
      int right = x;
      while(left > 0 && image.GetPixel(left - 1, top + 40) != margin)
      {
         left--;
      }
      while(right < image.Width && image.GetPixel(right, top + 40) != margin)
      {
         right++;
      }
      return Rectangle.FromLTRB(left, top, right, bottom);
   }
}
