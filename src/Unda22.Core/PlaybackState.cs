/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Match the fixed unsigned values of the native transport.</summary>
public enum PlaybackState : uint
{
   /// <summary>Preserve position until the next explicit play.</summary>
   Paused,



   /// <summary>Consume queued audio at the source rate.</summary>
   Playing,



   /// <summary>Require explicit recovery after losing the route.</summary>
   Lost,
}
