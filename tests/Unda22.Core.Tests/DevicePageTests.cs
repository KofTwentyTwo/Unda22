/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core.Tests;

/// <summary>Check how the splash shares its remaining time between whole rows.</summary>
public sealed class DevicePageTests
{
   /// <summary>Reserve a full interval for the last page and stop when the budget is gone.</summary>
   [Theory]
   [InlineData(7, 44, 38, 1400, 1, 200)]
   [InlineData(7, 44, 20.5, 1400, 2, 350)]
   [InlineData(7, 88, 20, 1001, 3, 333)]
   [InlineData(7, 110, 19, 901, 5, 450)]
   [InlineData(2, 44, 20, 900, 0, 0)]
   [InlineData(7, 44, 20, 0, 0, 0)]
   [InlineData(7, 44, 20, -1, 0, 0)]
   [InlineData(7, 44, 20, 2, 2, 1)]
   public void FitsRows(int rows, double height, double rowHeight, int remaining, int next, int delay)
   {
      Assert.Equal((next, delay), DevicePage.Next(rows, height, rowHeight, 3, remaining));
   }
}
