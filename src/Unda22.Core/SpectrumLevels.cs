/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using System.Runtime.InteropServices;


namespace Unda22.Core;

/// <summary>Six shader registers carry 24 packed pairs, with one byte each for level and held peak.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SpectrumLevels(Vector4 Sub, Vector4 Bass, Vector4 LowMid, Vector4 Mid, Vector4 HighMid, Vector4 Treble);
