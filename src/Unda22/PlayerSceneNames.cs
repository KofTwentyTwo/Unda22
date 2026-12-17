/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22;

internal static class PlayerSceneNames
{
   internal static string Label(this PlayerScene scene) => scene switch
   {
      PlayerScene.Spectrum => "Hi-Fi Spectrum",
      PlayerScene.StereoVu => "Stereo VU",
      _ => "Blue Hour",
   };
}
