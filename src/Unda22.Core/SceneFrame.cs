/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;


namespace Unda22.Core;

/// <summary>Three sixteen-byte shader registers with the final twelve bytes reserved.</summary>
[StructLayout(LayoutKind.Sequential, Size = 48)]
public readonly record struct SceneFrame(float Width, float Height, float Seconds, float Arc, float Bass, float Pluck, float Lead, float Harmonic, float Afterglow);
