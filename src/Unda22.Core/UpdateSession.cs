/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Updates;
using Velopack;


namespace Unda22.Core;

/// <summary>One public AppKit check. The caller controls the verified handoff.</summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateSession(InstalledUpdates? installed, UpdateFeed feed, IActivityLog log,
   Func<UpdateOffer, UpdateStep, Task<bool>>? confirm = null, Action<VelopackAsset>? launch = null) : IUpdateService
{
   /// <summary>Public failure text that omits private response details.</summary>
   private const string Unavailable = "Unda22 couldn’t verify the update.";



   /// <summary>Keep only the foreground offer eligible for approval.</summary>
   private UpdateOffer? _offer;



   /// <summary>Expose the offer tied to the current decision.</summary>
   internal UpdateOffer? Offer => _offer;



   /// <inheritdoc/>
   public bool IsSupported => installed is not null;



   /// <inheritdoc/>
   public string? CurrentVersion => installed?.Version;



   /// <summary>The player may close only after a successful handoff to the verified updater.</summary>
   public UpdateResult? Outcome { get; private set; }



   /// <inheritdoc/>
   public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
   {
      bool startup = confirm is null;
      _offer = null;
      Outcome = null;
      if(installed is null)
      {
         return UpdateCheckResult.Failed(Unavailable);
      }
      try
      {
         UpdateOffer? offer = await installed.FindAsync(feed, cancellationToken);
         cancellationToken.ThrowIfCancellationRequested();
         if(offer is null)
         {
            log.Info(startup ? "Updates · Startup check found no newer release." : "Updates · Manual check found no newer release.");
            Outcome = UpdateResult.Current;
            return UpdateCheckResult.UpToDate;
         }
         log.Info(startup ? "Updates · Startup check found a newer release for review." : "Updates · Newer release found. Waiting for download consent.");
         _offer = offer;
         return UpdateCheckResult.Available(offer.Version);
      }
      catch(UpdatePackageConflictException)
      {
         log.Error(UpdatePackageConflictException.Recovery);
         Outcome = UpdateResult.PackageConflict;
         return UpdateCheckResult.Failed(Unavailable);
      }
      catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
      {
         log.Info(startup ? "Updates · Startup check canceled." : "Updates · Manual check canceled.");
         return UpdateCheckResult.Failed(Unavailable);
      }
      catch(Exception error) when(error is HttpRequestException or OperationCanceledException)
      {
         if(startup)
         {
            log.Warning("Updates · Startup check could not retrieve release information.");
         }
         else
         {
            log.Error("Updates · Manual check could not retrieve release information.");
         }
         return UpdateCheckResult.Failed(Unavailable);
      }
      catch(Exception)
      {
         log.Error(startup ? "Updates · Startup check failed verification." : "Updates · Manual check failed verification.");
         return UpdateCheckResult.Failed(Unavailable);
      }
   }



   /// <inheritdoc/>
   public async Task<string?> DownloadAndApplyAsync(IProgress<int>? progress = null, CancellationToken cancellationToken = default)
   {
      UpdateOffer? offer = Interlocked.Exchange(ref _offer, null);
      if(installed is null || offer is null || confirm is null || launch is null)
      {
         return Unavailable;
      }

      //////////////////////////////////////////////////////////////
      // Record each decision once, before starting the next step. //
      //////////////////////////////////////////////////////////////
      async Task<bool> DecideAsync(UpdateOffer update, UpdateStep step)
      {
         bool accepted = await confirm(update, step);
         if(step == UpdateStep.Download)
         {
            log.Info(accepted ? "Updates · Download approved. Verifying the installer." : "Updates · Download postponed.");
         }
         else
         {
            log.Info(accepted ? "Updates · Restart approved. Rechecking the release." : "Updates · Restart postponed.");
         }
         return accepted;
      }

      try
      {
         Outcome = await installed.ApplyAsync(feed, offer, DecideAsync, launch, cancellationToken, progress);
         if(Outcome == UpdateResult.Restarting)
         {
            log.Info("Updates · Verified package handed to the updater for restart.");
            return null;
         }
         if(Outcome == UpdateResult.LaunchFailed)
         {
            log.Error("Updates · Updater could not start. Check again to retry.");
            return "Updater couldn’t start.";
         }
         return "Update postponed.";
      }
      catch(UpdatePackageConflictException)
      {
         log.Error(UpdatePackageConflictException.Recovery);
         Outcome = UpdateResult.PackageConflict;
         return Unavailable;
      }
      catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
      {
         log.Info("Updates · Update canceled.");
         return Unavailable;
      }
      catch(Exception)
      {
         log.Error("Updates · Could not download or verify the update. Try again or use a signed offline installer.");
         return Unavailable;
      }
   }
}
