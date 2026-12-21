/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Only an accepted handoff allows the player window to quit.</summary>
public enum UpdateResult
{
   /// <summary>The installed version needs no change.</summary>
   Current,



   /// <summary>The operation ended without authorizing restart.</summary>
   Deferred,



   /// <summary>The updater accepted the restart handoff.</summary>
   Restarting,



   /// <summary>The verified updater could not be started.</summary>
   LaunchFailed,



   /// <summary>Display a safe failure message without requesting a restart.</summary>
   Unavailable,



   /// <summary>A conflicting local package requires a manual install.</summary>
   PackageConflict,
}
