/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Version one stores the intent independently of the performance.</summary>
public sealed record StudioPreset(int Version, string Name, StudioTone Tone)
{
   public static IReadOnlyList<StudioPreset> Catalog { get; } = Array.AsReadOnly<StudioPreset>(
   [
      new(1, "Blue Hour", StudioTone.Original),
      new(1, "Midnight Protocol", new(70, 26, 44, 78, 74, 58, 28, 68)),
      new(1, "Solar Drift", new(52, 72, 34, 65, 36, 61, 82, 48)),
      new(1, "Deep Work", new(36, 18, 70, 46, 24, 20, 54, 86)),
      new(1, "Afterglow", new(31, 58, 85, 68, 33, 39, 66, 71)),
      new(1, "Momentum", new(84, 46, 48, 54, 76, 65, 62, 56)),
      new(1, "Event Horizon", new(64, 38, 28, 89, 65, 86, 16, 24)),
      new(1, "Zero Gravity", new(16, 41, 76, 82, 14, 30, 63, 74)),
   ]);
}
