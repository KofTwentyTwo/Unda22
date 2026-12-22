/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Graphics;

/// <summary>Reduce graphics load after repeated slow draws or a new audio deadline miss.</summary>
internal sealed class SceneBudget(bool reduced)
{
   /// <summary>Count consecutive expensive frames.</summary>
   private int _slow;



   /// <summary>Delay recovery until a stable interval has elapsed.</summary>
   private int _healthy;



   /// <summary>Detect new audio deadline misses between observations.</summary>
   private ulong? _late;



   /// <summary>Reduced motion keeps a separate low ceiling throughout a performance.</summary>
   internal int Rate { get; private set; } = reduced ? 12 : 60;



   /// <summary>Wait for four healthy seconds before probing a higher rate again.</summary>
   internal void Observe(TimeSpan elapsed, ulong late)
   {
      if(reduced)
      {
         return;
      }
      bool pressure = _late is { } previous && late > previous;
      _late = late;
      _slow = elapsed.TotalMilliseconds > 22 ? _slow + 1 : Math.Max(0, _slow - 1);
      if(pressure || _slow >= 12)
      {
         Rate = 30;
         _slow = 0;
         _healthy = 0;
      }
      else if(Rate == 30)
      {
         _healthy = elapsed.TotalMilliseconds < 12 ? _healthy + 1 : 0;
         if(_healthy >= 120)
         {
            Rate = 60;
            _healthy = 0;
         }
      }
   }
}
