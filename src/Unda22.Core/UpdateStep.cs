/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Each transfer and restart requires its own explicit decision.</summary>
public enum UpdateStep
{
   /// <summary>Approve transfer before fetching the installer.</summary>
   Download,



   /// <summary>Approve the restart independently of download consent.</summary>
   Restart,
}
