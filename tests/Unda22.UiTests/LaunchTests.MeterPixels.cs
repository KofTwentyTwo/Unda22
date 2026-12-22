/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Drawing;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Tools;
using FlaUI.UIA3;


namespace Unda22.UiTests;

/// <summary>Inspect the desktop composition after Windows scales the swap chain.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Switch the paused overlay directly between instruments and check their visible edges.</summary>
   private void CheckMeterPixels(Application process, UIA3Automation automation, Window display, Button visuals, WindowsLifecycle windows)
   {
      nint handle = display.Properties.NativeWindowHandle.Value;
      windows.Press(handle, Windows.System.VirtualKey.F1);
      Button picker = Find(display, "FullScreenVisuals").AsButton();
      Choose(process, automation, picker, "Spectrum");
      ExpectVisual(visuals, "Hi-Fi Spectrum · Full screen");
      CheckFrame(HasSpectrumGrid, "24 bands × 28 rows");
      windows.Press(handle, Windows.System.VirtualKey.F1);
      Choose(process, automation, picker, "StereoVu");
      ExpectVisual(visuals, "Stereo VU · Full screen");
      CheckFrame(HasMeterFaces, "both VU faces");
      windows.Press(handle, Windows.System.VirtualKey.F1);

      // Wait for a complete composition before reading the display in physical pixels.
      void CheckFrame(Func<Bitmap, bool> matches, string description)
      {
         // On small displays the controls can cover the upper right cells.
         WaitForIdle(display);
         const int PerMonitorAwareV2 = -4;
         nint previous = WindowsLifecycle.SetThreadDpiAwarenessContext(PerMonitorAwareV2);
         Assert.NotEqual(0, previous);
         try
         {
            Rectangle bounds = display.BoundingRectangle;
            output.WriteLine($"Checking {description} at {bounds.Width} × {bounds.Height}, {WindowsLifecycle.GetDpiForWindow(handle)} DPI");
            Assert.True(Retry.WhileFalse(() =>
            {
               if(display.IsOffscreen || display.BoundingRectangle != bounds)
               {
                  return false;
               }
               using CaptureImage frame = Capture.Rectangle(bounds);
               return matches(frame.Bitmap);
            }, TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(200)).Success, $"Missing {description}");
         }
         finally
         {
            Assert.NotEqual(0, WindowsLifecycle.SetThreadDpiAwarenessContext(previous));
         }
      }
   }



   /// <summary>Reject a lost right edge or bottom row even when the rest of the panel is painted.</summary>
   [Fact]
   [Trait("Category", "FullScreen")]
   public void RejectsClippedMeterFrames()
   {
      using var frame = new Bitmap(1000, 500);
      using var canvas = System.Drawing.Graphics.FromImage(frame);
      canvas.Clear(Color.Black);
      for(int column = 0; column < 24; column++)
      {
         for(int row = 0; row < 28; row++)
         {
            canvas.FillRectangle(Brushes.Orange, 73 + column * 36, 67 + row * 13, 24, 9);
         }
      }
      Assert.True(HasSpectrumGrid(frame));
      canvas.FillRectangle(Brushes.Black, 0, 420, 1000, 80);
      Assert.False(HasSpectrumGrid(frame));

      canvas.Clear(Color.Black);
      canvas.FillRectangle(Brushes.Gold, 43, 140, 430, 220);
      canvas.FillRectangle(Brushes.Gold, 527, 140, 430, 220);
      Assert.True(HasMeterFaces(frame));
      canvas.FillRectangle(Brushes.Black, 920, 0, 80, 500);
      Assert.False(HasMeterFaces(frame));
   }



   /// <summary>Even paused cells are warm against dark glass. Compare each center with its adjacent gap.</summary>
   private static bool HasSpectrumGrid(Bitmap frame)
   {
      for(int row = 0; row < 28; row++)
      {
         int y = (int)(frame.Height * (1 - .136 - (row + .5) * .735 / 28));
         for(int band = 0; band < 24; band++)
         {
            int x = (int)(frame.Width * (.067 + (band + .5) * .866 / 24));
            int gap = (int)(frame.Width * (.067 + band * .866 / 24));
            if(frame.GetPixel(x, y).R - frame.GetPixel(gap, y).R < 8)
            {
               return false;
            }
         }
      }
      return true;
   }



   /// <summary>Probe the four illuminated corners inside each face, clear of the scales and needles.</summary>
   private static bool HasMeterFaces(Bitmap frame)
   {
      if(frame.GetPixel(frame.Width / 2, frame.Height / 2).R > 100)
      {
         return false;
      }
      bool stacked = frame.Width < frame.Height * 1.28;
      double width = stacked ? Math.Min(frame.Width * .94, frame.Height / 1.34) : Math.Min(frame.Width / 2.12, frame.Height / .72);
      foreach(int side in new[] { -1, 1 })
      {
         double cx = frame.Width * .5 + (stacked ? 0 : side * .514 * width);
         double cy = frame.Height * .5 + (stacked ? side * .317 * width : 0);
         foreach(double x in new[] { -.405, .405 })
         {
            foreach(double y in new[] { -.19, .13 })
            {
               Color pixel = frame.GetPixel((int)(cx + x * width), (int)(cy + y * width));
               if(pixel.R < 140 || pixel.G < 100 || pixel.R <= pixel.B)
               {
                  return false;
               }
            }
         }
      }
      return true;
   }
}
