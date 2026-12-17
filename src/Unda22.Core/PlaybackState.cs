/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Match the fixed unsigned values of the native transport.</summary>
public enum PlaybackState : uint
{
   Paused,
   Playing,
   Lost,
}
