/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;


namespace Unda22.Core;

/// <summary>Retain the listener's gain and normal window rectangle. Never persist playback consent.</summary>
public sealed class PlayerSettings : ShellSettings
{
   /// <summary>Initial volume as a percentage of full scale.</summary>
   internal const double DefaultVolume = 20;



   /// <summary>Only a locally verified, installed copy may check for updates.</summary>
   public PlayerSettings()
   {
      CheckForUpdatesOnStartup = true;
      ThemeKind = AppTheme.Dark;
   }



   /// <summary>Choose the native synthesis clock for the next session.</summary>
   public bool ReferenceRate { get; set; } = true;



   /// <summary>Show the current phrase and the next turn in the score.</summary>
   public bool ShowNotes { get; set; } = true;



   /// <summary>Restore the style inside the player. An explicit null keeps visuals off.</summary>
   public PlayerScene? Visual { get; set; } = PlayerScene.BlueHour;



   /// <summary>Keep a first launch quiet.</summary>
   public double Volume { get; set; } = DefaultVolume;



   /// <summary>Remember what Unmute should restore without changing a silent startup.</summary>
   public double LastAudibleVolume { get; set; } = DefaultVolume;



   /// <summary>Older muted profiles have no restore level. Keep their original Unmute behavior.</summary>
   internal static double RestoreLevel(double value) => value is > 0 and <= 100 ? value : DefaultVolume;



   /// <summary>Last normal bounds in virtual desktop pixels, including negative origins.</summary>
   public WindowBounds? Bounds { get; set; }



   /// <summary>Retry one rejected AppKit file replacement immediately, including the last save on Quit.</summary>
   /// <param name="replace">The store's atomic Save operation. A false result leaves the previous file intact.</param>
   public bool TrySave(Func<PlayerSettings, bool> replace)
   {
      ArgumentNullException.ThrowIfNull(replace);
      return replace(this) || replace(this);
   }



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
         Volume = DefaultVolume;
      }
      LastAudibleVolume = RestoreLevel(LastAudibleVolume);
      if(Bounds is { Width: <= 0 or > 32768 } or { Height: <= 0 or > 32768 } or { X: < -131072 or > 131072 } or { Y: < -131072 or > 131072 })
      {
         Bounds = null;
      }
   }
}
