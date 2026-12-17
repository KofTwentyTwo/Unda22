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



   /// <summary>Without both callbacks the startup check is advisory only. Automatic installation waits for Quit.</summary>
   public async Task<string?> CheckAtStartupAsync(InstalledUpdates? installed, UpdateFeed feed, IActivityLog log, CancellationToken cancellationToken,
      Func<string, Task<bool>>? waitForQuit = null, Action<VelopackAsset>? install = null)
   {
      if(installed is null || !settings.CheckForUpdatesOnStartup || cancellationToken.IsCancellationRequested)
      {
         return null;
      }

      var service = new UpdateSession(installed, feed, log);
      UpdateCheckResult result = await service.CheckAsync(cancellationToken);
      if(waitForQuit is null || install is null || service.Offer is not { } offer)
      {
         return cancellationToken.IsCancellationRequested ? null : result.AvailableVersion;
      }

      Task<bool> Decide(UpdateOffer update, UpdateStep step) =>
         step == UpdateStep.Download ? Task.FromResult(true) : waitForQuit(update.Version);

      log.Info($"Updates · Downloading and verifying {offer.Version} for installation on Quit.");
      UpdateResult outcome = await installed.ApplyAsync(feed, offer, Decide, install, cancellationToken);
      log.Info($"Updates · Automatic handoff for {offer.Version} returned {outcome}.");
      return null;
   }
}
