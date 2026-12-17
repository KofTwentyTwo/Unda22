/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Secrets;
using KofTwentyTwo.AppKit.Updates;


namespace Unda22.Core;

/// <summary>Use the channel's per-user vault only with an explicit choice to save a release credential.</summary>
[SupportedOSPlatform("windows")]
public sealed class UpdatePreferences(PlayerSettings settings, ISecretVault vault, Func<bool> save)
{
   private const string Key = "git.kof22.com/KofTwentyTwo/Unda22/releases";



   /// <summary>Persist only the preference in settings. Fail closed if either write fails.</summary>
   public bool Enable(string token)
   {
      if(string.IsNullOrWhiteSpace(token))
      {
         return false;
      }
      try
      {
         vault.Store(Key, token);
         settings.CheckForUpdatesOnStartup = true;
         if(TrySave())
         {
            return true;
         }
         settings.CheckForUpdatesOnStartup = false;
         vault.Delete(Key);
      }
      catch(Exception)
      {
         settings.CheckForUpdatesOnStartup = false;
      }
      return false;
   }



   /// <summary>Disable checks immediately and still try to forget the credential if saving fails.</summary>
   public bool Forget()
   {
      settings.CheckForUpdatesOnStartup = false;
      bool saved = TrySave();
      try
      {
         vault.Delete(Key);
         return saved;
      }
      catch(Exception)
      {
         return false;
      }
   }



   private bool TrySave()
   {
      try
      {
         return save();
      }
      catch(Exception)
      {
         return false;
      }
   }



   /// <summary>A legacy preference by itself never authorizes network access.</summary>
   public string? SavedToken()
   {
      try
      {
         return settings.CheckForUpdatesOnStartup && vault.TryRetrieve(Key) is string token && !string.IsNullOrWhiteSpace(token) ? token : null;
      }
      catch(Exception)
      {
         return null;
      }
   }



   /// <summary>Return only a version for a passive notice. No dialogs, downloads or restarts.</summary>
   public async Task<string?> CheckAtStartupAsync(InstalledUpdates? installed, UpdateFeed feed, CancellationToken cancellationToken)
   {
      if(installed is null || !settings.CheckForUpdatesOnStartup || cancellationToken.IsCancellationRequested)
      {
         return null;
      }

      string? token = await Task.Run(SavedToken);
      if(token is null || cancellationToken.IsCancellationRequested)
      {
         return null;
      }
      var service = new UpdateSession(installed, feed, token);
      UpdateCheckResult result = await service.CheckAsync(cancellationToken);
      return cancellationToken.IsCancellationRequested ? null : result.AvailableVersion;
   }
}
