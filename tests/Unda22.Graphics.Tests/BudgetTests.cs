/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Graphics.Tests;

/// <summary>Keep the frame rate response independent of test machine speed.</summary>
public sealed class BudgetTests
{
   /// <summary>One spike is harmless. Sustained overload reduces the rate until recovery is stable.</summary>
   [Fact]
   public void RecoversOnlyAfterSustainedHeadroom()
   {
      var budget = new SceneBudget(reduced: false);
      for(int i = 0; i < 11; ++i)
      {
         budget.Observe(TimeSpan.FromMilliseconds(26), 0);
      }
      Assert.Equal(60, budget.Rate);
      budget.Observe(TimeSpan.FromMilliseconds(26), 0);
      Assert.Equal(30, budget.Rate);
      for(int i = 0; i < 119; ++i)
      {
         budget.Observe(TimeSpan.FromMilliseconds(5), 0);
      }
      Assert.Equal(30, budget.Rate);
      budget.Observe(TimeSpan.FromMilliseconds(5), 0);
      Assert.Equal(60, budget.Rate);
      budget.Observe(TimeSpan.FromMilliseconds(4), 1);
      Assert.Equal(30, budget.Rate);
   }



   /// <summary>Neither load nor a later recovery should override reduced motion.</summary>
   [Fact]
   public void RespectsReducedMotion()
   {
      var budget = new SceneBudget(reduced: true);
      for(int i = 0; i < 180; ++i)
      {
         budget.Observe(i < 40 ? TimeSpan.FromMilliseconds(42) : TimeSpan.Zero, 1);
         Assert.Equal(12, budget.Rate);
      }
   }
}
