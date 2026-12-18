/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Updates;
using Velopack;


namespace Unda22.Core;

/// <summary>Anonymous checks and optional installation on intentional exit for verified installations.</summary>
[SupportedOSPlatform("windows")]
public sealed class UpdatePreferences(PlayerSettings settings, Func<bool> save)
{
   /// <summary>Do not enable background access if the preference cannot be saved.</summary>
   public bool SetEnabled(bool enabled)
   {
      settings.CheckForUpdatesOnStartup = enabled;
      try
      {
         if(save())
         {
            return true;
         }
      }
      catch(Exception)
      {
         // Keep the player usable even if the settings path becomes unavailable.
      }
      settings.CheckForUpdatesOnStartup = false;
      return false;
   }



   /// <summary>Without both callbacks the startup check is advisory only. Wait for Quit or an approved restart.</summary>
   public async Task<string?> CheckAtStartupAsync(InstalledUpdates? installed, UpdateFeed feed, IActivityLog log, CancellationToken cancellationToken,
      Action<PendingUpdate>? ready = null, Action<VelopackAsset, bool>? install = null)
   {
      if(installed is null || !settings.CheckForUpdatesOnStartup || cancellationToken.IsCancellationRequested)
      {
         return null;
      }

      var service = new UpdateSession(installed, feed, log);
      UpdateCheckResult result = await service.CheckAsync(cancellationToken);
      if(ready is null || install is null || service.Offer is not { } offer)
      {
         return cancellationToken.IsCancellationRequested ? null : result.AvailableVersion;
      }

      var pending = new PendingUpdate(offer);
      await pending.ApplyAsync(installed, feed, log, ready, install, cancellationToken);
      return null;
   }
}
