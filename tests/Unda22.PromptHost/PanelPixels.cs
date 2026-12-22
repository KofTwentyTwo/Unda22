/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Check the composed pixels in the test panel, after scaling and clipping.</summary>
internal sealed class PanelPixels
{
   /// <summary>Retain the captured frame during pixel checks.</summary>
   private readonly byte[] _pixels;



   /// <summary>Locate each row in the captured buffer.</summary>
   private readonly int _stride;



   /// <summary>Limit comparisons to the panel rectangle.</summary>
   private readonly RectInt32 _panel;



   /// <summary>Check rendered panel bounds independently of the scene layout.</summary>
   internal PanelPixels(SoftwareBitmap image, RectInt32 panel)
   {
      _panel = panel;
      if(panel.X < 0 || panel.Y < 0 || panel.X + panel.Width > image.PixelWidth || panel.Y + panel.Height > image.PixelHeight)
      {
         throw new InvalidOperationException($"Panel {panel.X}, {panel.Y}, {panel.Width}x{panel.Height} outside frame {image.PixelWidth} x {image.PixelHeight}.");
      }
      _stride = image.PixelWidth;
      _pixels = new byte[4 * _stride * image.PixelHeight];
      image.CopyToBuffer(_pixels.AsBuffer());
   }



   /// <summary>Each frame must match exactly one scene, even during a switch from the previous style.</summary>
   internal void RequireScene(PlayerScene expected)
   {
      string? spectrum = SpectrumError();
      string? vu = VuError();
      string? eclipse = EclipseError(checkWater: true);
      string? error = expected switch
      {
         PlayerScene.Spectrum => spectrum,
         PlayerScene.StereoVu => vu,
         PlayerScene.BlueHour => eclipse,
         _ => throw new ArgumentOutOfRangeException(nameof(expected)),
      };
      if(error is not null)
      {
         throw new InvalidOperationException(error);
      }
      if(new[] { spectrum, vu, eclipse }.Count(result => result is null) != 1)
      {
         throw new InvalidOperationException($"Ambiguous {expected} frame at {_panel.Width}x{_panel.Height}. " +
            $"Matches spectrum {spectrum is null}, VU {vu is null}, eclipse {eclipse is null}.");
      }
   }



   /// <summary>Identify a missing or clipped spectrum band.</summary>
   private string? SpectrumError()
   {
      if(MarginError() is { } error)
      {
         return error;
      }
      for(int band = 0; band < 24; ++band)
      {
         for(int row = 0; row < 28; ++row)
         {
            int x = (int)(_panel.Width * (0.067 + 0.866 * (band + 0.5) / 24));
            int y = _panel.Height - 1 - (int)(_panel.Height * (0.136 + 0.735 * (row + 0.5) / 28));
            int offset = Offset(x, y);
            if(_pixels[offset + 2] < 135 || _pixels[offset] > 210)
            {
               return $"Missing spectrum cell {band}, {row} at {x}, {y} in {_panel.X}, {_panel.Y}, {_panel.Width}x{_panel.Height}.";
            }
         }
      }
      return null;
   }



   /// <summary>Check that drawing stays inside the expected margin.</summary>
   private string? MarginError()
   {
      int w = _panel.Width;
      int h = _panel.Height;
      foreach((int x, int y) in new[] { (w / 2, 2), (w / 2, h - 3), (2, h / 2), (w - 3, h / 2) })
      {
         if(_pixels[Offset(x, y) + 2] >= 130)
         {
            return $"Expected a dark margin at {x}, {y}.";
         }
      }
      return null;
   }



   /// <summary>Both paper faces must fit inside the glass, with similar illuminated areas.</summary>
   private string? VuError()
   {
      if(MarginError() is { } error)
      {
         return error;
      }
      int w = _panel.Width;
      int h = _panel.Height;
      bool stacked = w < 1.28 * h;
      int[] faces = new int[2];
      for(int y = 0; y < h; ++y)
      {
         for(int x = 0; x < w; ++x)
         {
            int pixel = Offset(x, y);
            // Cream paper has substantially more blue than the amber spectrum cells.
            if(_pixels[pixel + 1] > 140 && _pixels[pixel + 2] > 180 && _pixels[pixel] is > 95 and < 210)
            {
               ++faces[(stacked ? y < h / 2 : x < w / 2) ? 0 : 1];
            }
         }
      }
      if(faces.Min() < 0.04 * w * h || faces.Min() < 0.95 * faces.Max())
      {
         return $"Unequal or missing VU faces in {w}x{h}. Found {faces[0]} and {faces[1]} pixels.";
      }
      return null;
   }



   /// <summary>The splash and About panels cover the water with a text scrim.</summary>
   internal void RequireBlueHour()
   {
      if(EclipseError(checkWater: false) is { } error)
      {
         throw new InvalidOperationException(error);
      }
   }



   /// <summary>Look for the dark disc and light on each side in the opening scene.</summary>
   private string? EclipseError(bool checkWater)
   {
      int w = _panel.Width;
      int h = _panel.Height;
      double aspect = (double)w / h;
      int cx = (int)(w * 0.5 + 0.098 * h * Math.Clamp(aspect - 0.93, 0, 1.5));
      int cy = (int)(h * (aspect < 1.2 ? 0.44 : 0.4));
      int reach = (int)(Math.Min(w, h) * 0.33);
      int radius = Math.Min(w, h) / 16;
      if(_pixels[Offset(cx, cy) + 2] > 60 || _pixels[Offset(cx - radius, cy - radius) + 2] > 60 ||
         _pixels[Offset(cx + radius, cy + radius) + 2] > 60 || !Lit(-1) || !Lit(1))
      {
         return $"Missing eclipse in {w}x{h}.";
      }
      if(checkWater && (!Reflected(cx, 0.78) || !Reflected(cx, 0.92)))
      {
         return $"Missing water reflection below the eclipse in {w}x{h}.";
      }
      return null;

      ////////////////////////////////////////////////////////////////
      // Classify a sampled pixel relative to the panel background. //
      ////////////////////////////////////////////////////////////////
      bool Lit(int sign)
      {
         for(int i = reach / 3; i < reach; ++i)
         {
            int pixel = Offset(cx + sign * i, cy);
            if(Math.Max(_pixels[pixel], _pixels[pixel + 2]) > 110)
            {
               return true;
            }
         }
         return false;
      }
   }



   /// <summary>Compare reflected light with the water on both sides. Average over ripples instead of one glint.</summary>
   private bool Reflected(int center, double depth)
   {
      int span = Math.Min(_panel.Width, _panel.Height);
      int side = span / 3;
      int left = 0;
      int middle = 0;
      int right = 0;
      const int Rows = 16;
      const int Columns = 15;
      for(int row = 0; row < Rows; ++row)
      {
         int y = (int)(_panel.Height * (depth + 0.04 * row / Rows));
         for(int column = 0; column < Columns; ++column)
         {
            int x = center + (column - Columns / 2) * span / (10 * Columns);
            left += _pixels[Offset(x - side, y) + 2];
            middle += _pixels[Offset(x, y) + 2];
            right += _pixels[Offset(x + side, y) + 2];
         }
      }
      return middle > Math.Max(left, right) + 20 * Rows * Columns;
   }



   /// <summary>Map a coordinate to its packed pixel offset.</summary>
   private int Offset(int x, int y) => 4 * (_stride * (_panel.Y + y) + _panel.X + x);
}
