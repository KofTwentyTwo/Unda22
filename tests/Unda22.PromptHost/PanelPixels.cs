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
   private readonly byte[] _pixels;
   private readonly int _stride;
   private readonly RectInt32 _panel;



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



   internal void RequireSpectrum()
   {
      RequireDarkMargins();
      for(int band = 0; band < 24; ++band)
      {
         for(int row = 0; row < 28; ++row)
         {
            int x = (int)(_panel.Width * (0.067 + 0.866 * (band + 0.5) / 24));
            int y = _panel.Height - 1 - (int)(_panel.Height * (0.136 + 0.735 * (row + 0.5) / 28));
            int offset = Offset(x, y);
            if(_pixels[offset + 2] < 135 || _pixels[offset] > 210)
            {
               throw new InvalidOperationException($"Missing spectrum cell {band}, {row} at {x}, {y} in {_panel.X}, {_panel.Y}, {_panel.Width}x{_panel.Height}.");
            }
         }
      }
   }



   private void RequireDarkMargins()
   {
      int w = _panel.Width;
      int h = _panel.Height;
      foreach((int x, int y) in new[] { (w / 2, 2), (w / 2, h - 3), (2, h / 2), (w - 3, h / 2) })
      {
         if(_pixels[Offset(x, y) + 2] >= 130)
         {
            throw new InvalidOperationException($"Expected a dark margin at {x}, {y}.");
         }
      }
   }



   /// <summary>Both paper faces must fit inside the glass, with similar illuminated areas.</summary>
   internal void RequireVu()
   {
      RequireDarkMargins();
      int w = _panel.Width;
      int h = _panel.Height;
      bool stacked = w < 1.28 * h;
      int[] faces = new int[2];
      for(int y = 0; y < h; ++y)
      {
         for(int x = 0; x < w; ++x)
         {
            int pixel = Offset(x, y);
            if(_pixels[pixel + 1] > 140 && _pixels[pixel + 2] > 180 && _pixels[pixel] < 210)
            {
               ++faces[(stacked ? y < h / 2 : x < w / 2) ? 0 : 1];
            }
         }
      }
      if(faces.Min() < 0.04 * w * h || faces.Min() < 0.95 * faces.Max())
      {
         throw new InvalidOperationException($"Unequal or missing VU faces in {w}x{h}. Found {faces[0]} and {faces[1]} pixels.");
      }
   }



   /// <summary>Look for the dark disc and light on each side in the paused opening scene.</summary>
   internal void RequireBlueHour()
   {
      int w = _panel.Width;
      int h = _panel.Height;
      double aspect = (double)w / h;
      int cx = (int)(w * 0.5 + 0.098 * h * Math.Clamp(aspect - 0.93, 0, 1.5));
      int cy = (int)(h * (aspect < 1.2 ? 0.44 : 0.4));
      int reach = (int)(Math.Min(w, h) * 0.33);
      if(_pixels[Offset(cx, cy) + 2] > 60 || !Lit(-1) || !Lit(1))
      {
         throw new InvalidOperationException($"Missing eclipse in {w}x{h}.");
      }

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



   private int Offset(int x, int y) => 4 * (_stride * (_panel.Y + y) + _panel.X + x);
}
