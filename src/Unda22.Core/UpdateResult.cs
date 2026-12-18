/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Only an accepted handoff allows the player window to quit.</summary>
public enum UpdateResult
{
   Current,
   Deferred,
   Restarting,
   LaunchFailed,
   /// <summary>Display a safe failure message without requesting a restart.</summary>
   Unavailable,
   /// <summary>A conflicting local package requires a manual install.</summary>
   PackageConflict,
}
