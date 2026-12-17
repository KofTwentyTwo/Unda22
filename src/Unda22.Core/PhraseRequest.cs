/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>The planner consumes a single request on the next available phrase boundary.</summary>
public enum PhraseRequest : uint
{
   None,
   Hold,
   Flow,
   Move,
}
