/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Compare the running build with the local Velopack installation before checking for updates.</summary>
public sealed record UpdateInstallation(string? Package, string? Channel, string? InstalledVersion, string? BuildVersion,
   bool Portable, string Player, string Helper, string Packages);
