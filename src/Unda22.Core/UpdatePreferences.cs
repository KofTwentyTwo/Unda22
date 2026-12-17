/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Updates;


namespace Unda22.Core;

/// <summary>Only an explicit preference enables anonymous checks for verified installations.</summary>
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



   /// <summary>Return only a version for a passive notice. No dialogs, downloads or restarts.</summary>
   public async Task<string?> CheckAtStartupAsync(InstalledUpdates? installed, UpdateFeed feed, IActivityLog log, CancellationToken cancellationToken)
   {
      if(installed is null || !settings.CheckForUpdatesOnStartup || cancellationToken.IsCancellationRequested)
      {
         return null;
      }

      var service = new UpdateSession(installed, feed, log);
      UpdateCheckResult result = await service.CheckAsync(cancellationToken);
      return cancellationToken.IsCancellationRequested ? null : result.AvailableVersion;
   }
}
