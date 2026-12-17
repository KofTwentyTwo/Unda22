/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Graphics.Tests;

/// <summary>Report physical-device captures as skipped unless the caller supplied an evidence directory.</summary>
internal sealed class HardwareTheoryAttribute : TheoryAttribute
{
   /// <summary>Prevent an ordinary developer run from allocating a 5K physical device target.</summary>
   public HardwareTheoryAttribute()
   {
      if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR")))
      {
         Skip = "The physical GPU suite requires UNDA22_CAPTURE_DIR.";
      }
   }
}
