/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Give each page of startup devices a share of the time left after discovery.</summary>
public static class DevicePage
{
   /// <summary>Include spacing only between rows. Zero advance leaves the final page on screen until dismissal.</summary>
   public static (int Advance, int DelayMilliseconds) Next(int rows, double height, double rowHeight, double spacing, int remainingMilliseconds)
   {
      int visible = Math.Max(1, (int)((height + spacing) / (rowHeight + spacing)));
      if(rows <= visible || remainingMilliseconds <= 0)
      {
         return default;
      }
      int pages = 1 + (rows - 1) / visible;
      return (visible, Math.Max(1, remainingMilliseconds / pages));
   }
}
