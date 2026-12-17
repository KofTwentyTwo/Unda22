/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;


namespace Unda22.Core;

/// <summary>Retain the listener's gain and normal window rectangle. Never persist playback consent.</summary>
public sealed class PlayerSettings : ShellSettings
{
   /// <summary>Keep the AppKit splash default and start quietly without a network check.</summary>
   public PlayerSettings()
   {
      CheckForUpdatesOnStartup = false;
      ThemeKind = AppTheme.Dark;
   }



   /// <summary>Choose the native synthesis clock for the next session.</summary>
   public bool ReferenceRate { get; set; } = true;



   /// <summary>Show the current phrase and the next turn in the score.</summary>
   public bool ShowNotes { get; set; } = true;



   /// <summary>Restore the style inside the player. An explicit null keeps visuals off.</summary>
   public PlayerScene? Visual { get; set; } = PlayerScene.BlueHour;



   /// <summary>Keep a first launch quiet.</summary>
   public double Volume { get; set; } = 20;



   /// <summary>Last normal bounds in virtual desktop pixels, including negative origins.</summary>
   public WindowBounds? Bounds { get; set; }



   /// <summary>Discard nonsensical values from a damaged or hand-edited preferences file.</summary>
   public override void Sanitize()
   {
      base.Sanitize();
      if(Visual is { } style && !Enum.IsDefined(style))
      {
         Visual = PlayerScene.BlueHour;
      }
      if(!double.IsFinite(Volume) || Volume is < 0 or > 100)
      {
         Volume = 20;
      }
      if(Bounds is { Width: <= 0 or > 32768 } or { Height: <= 0 or > 32768 } or { X: < -131072 or > 131072 } or { Y: < -131072 or > 131072 })
      {
         Bounds = null;
      }
   }
}
