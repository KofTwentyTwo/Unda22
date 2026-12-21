/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22;

/// <summary>Share scene names across controls and status text.</summary>
internal static class PlayerSceneNames
{
   /// <summary>Translate the scene selection to the name shown in the player.</summary>
   internal static string Label(this PlayerScene scene) => scene switch
   {
      PlayerScene.Spectrum => "Hi-Fi Spectrum",
      PlayerScene.StereoVu => "Stereo VU",
      _ => "Blue Hour",
   };
}
