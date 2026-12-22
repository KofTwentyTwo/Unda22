/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Keep the selection menu available even if the optional Direct3D library cannot load.</summary>
public enum PlayerScene
{
   /// <summary>The eclipse over water.</summary>
   BlueHour = 0,



   /// <summary>The 24-band stereo spectrum.</summary>
   Spectrum = 1,



   /// <summary>Two independent analog meters.</summary>
   StereoVu = 2,
}
