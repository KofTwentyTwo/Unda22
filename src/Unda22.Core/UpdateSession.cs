/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Updates;
using Velopack;


namespace Unda22.Core;

/// <summary>One private AppKit check. Only foreground sessions have the callbacks needed to apply an offer.</summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateSession(InstalledUpdates? installed, UpdateFeed feed, string token,
   Func<UpdateOffer, UpdateStep, Task<bool>>? confirm = null, Action<VelopackAsset>? launch = null) : IUpdateService
{
   private const string Unavailable = "Unda22 couldn’t verify the update.";
   private UpdateOffer? _offer;



   /// <inheritdoc/>
   public bool IsSupported => installed is not null;



   /// <inheritdoc/>
   public string? CurrentVersion => installed?.Version;



   /// <summary>The player may close only after a successful handoff to the verified updater.</summary>
   public UpdateResult? Outcome { get; private set; }



   /// <inheritdoc/>
   public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
   {
      _offer = null;
      Outcome = null;
      if(installed is null)
      {
         return UpdateCheckResult.Failed(Unavailable);
      }
      try
      {
         UpdateOffer? offer = await installed.FindAsync(feed, token, cancellationToken);
         cancellationToken.ThrowIfCancellationRequested();
         if(offer is null)
         {
            Outcome = UpdateResult.Current;
            return UpdateCheckResult.UpToDate;
         }
         _offer = offer;
         return UpdateCheckResult.Available(offer.Version);
      }
      catch(Exception)
      {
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
      try
      {
         Outcome = await installed.ApplyAsync(feed, token, offer, confirm, launch, cancellationToken, progress);
         return Outcome switch
         {
            UpdateResult.Restarting => null,
            UpdateResult.LaunchFailed => "Updater couldn’t start.",
            _ => "Update postponed.",
         };
      }
      catch(Exception)
      {
         return Unavailable;
      }
   }
}
