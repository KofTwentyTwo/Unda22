/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Keep a reachable title bar on a connected monitor, even if the last display went away.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly record struct WindowBounds(int X, int Y, int Width, int Height)
{
   /// <summary>Smallest player width in effective pixels. WinUI scales this value for its monitor.</summary>
   public const int MinimumWidth = 340;



   /// <summary>Smallest player height in effective pixels.</summary>
   public const int MinimumHeight = 360;



   /// <summary>Width of the mini player in effective pixels, including its inset.</summary>
   public const int TrayWidth = 360;



   /// <summary>Center over the tray icon and fall below a top-mounted taskbar when necessary.</summary>
   public static WindowBounds AtTray(WindowBounds work, int iconX, int iconY, double scale, double contentHeight)
   {
      int margin = (int)Math.Ceiling(8 * scale);
      int width = Math.Min(work.Width, (int)Math.Ceiling(TrayWidth * scale));
      int height = Math.Min(work.Height, (int)Math.Ceiling(contentHeight * scale));
      int x = iconX - (width / 2);
      int y = iconY - height - margin;
      if(y < work.Y)
      {
         y = iconY + margin;
      }
      int inset = Math.Min(margin, (work.Width - width) / 2);
      return new WindowBounds(Math.Clamp(x, work.X + inset, work.X + work.Width - width - inset),
         Math.Clamp(y, work.Y, work.Y + work.Height - height), width, height);
   }



   /// <summary>Repair saved pixel bounds for the current work area and DPI.</summary>
   public static WindowBounds Place(WindowBounds? saved, WindowBounds work, double scale)
   {
      int minWidth = (int)Math.Round(MinimumWidth * scale, MidpointRounding.AwayFromZero);
      int minHeight = (int)Math.Round(MinimumHeight * scale, MidpointRounding.AwayFromZero);
      int width = Math.Min(work.Width, Math.Max(minWidth, saved?.Width ?? (int)(560 * scale)));
      int height = Math.Min(work.Height, Math.Max(minHeight, saved?.Height ?? (int)(470 * scale)));
      int x = saved?.X ?? work.X + ((work.Width - width) / 2);
      int y = saved?.Y ?? work.Y + ((work.Height - height) / 2);
      return new WindowBounds(Math.Clamp(x, work.X, work.X + work.Width - width), Math.Clamp(y, work.Y, work.Y + work.Height - height), width, height);
   }
}
