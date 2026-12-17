/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using System.Runtime.InteropServices;


namespace Unda22.Core;

/// <summary>Three scene registers followed by six registers of spectrum data.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SceneFrame(float Width, float Height, float Seconds, float Arc, float Bass, float Pluck, float Lead, float Harmonic, float Afterglow)
{
   /// <summary>X selects eclipse, spectrum or VU. Y and Z are the two analog needle deflections.</summary>
   public Vector3 Meter { get; init; }



   /// <summary>Low to high frequency levels, paired with peak markers.</summary>
   public SpectrumLevels Bands { get; init; }
}
