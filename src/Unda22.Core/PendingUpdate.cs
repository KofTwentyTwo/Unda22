/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using KofTwentyTwo.AppKit.Logging;
using Velopack;


namespace Unda22.Core;

/// <summary>One verified download can be claimed by Quit or an approved restart, exactly once.</summary>
public sealed class PendingUpdate
{
   /// <summary>The exact offer awaiting a terminal decision.</summary>
   private readonly UpdateOffer _offer;



   /// <summary>Resolve once on restart approval or ordinary exit.</summary>
   private readonly TaskCompletionSource<CancellationToken?> _decision = new(TaskCreationOptions.RunContinuationsAsynchronously);



   /// <summary>Allow the UI to await the installer handoff.</summary>
   private readonly TaskCompletionSource<UpdateResult> _outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);



   /// <summary>Only the automatic check may announce a verified package.</summary>
   internal PendingUpdate(UpdateOffer offer)
   {
      _offer = offer;
   }



   /// <summary>The release shown in the player and the restart prompt must agree.</summary>
   public string Version => _offer.Version;



   /// <summary>Exit without relaunching unless a restart was already approved.</summary>
   public bool TryInstallOnQuit() => _decision.TrySetResult(null);



   /// <summary>Leave the package ready on Later. Once approved, cancellation also stops the final verification.</summary>
   public async Task<UpdateResult> RestartAsync(Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken)
   {
      if(_decision.Task.IsCompleted || cancellationToken.IsCancellationRequested || !await confirm(_offer, UpdateStep.Restart) ||
         cancellationToken.IsCancellationRequested || !_decision.TrySetResult(cancellationToken))
      {
         return UpdateResult.Deferred;
      }
      return await _outcome.Task;
   }



   /// <summary>Keep the staged file under the same verification and cancellation rules for both actions.</summary>
   [SupportedOSPlatform("windows")]
   internal async Task ApplyAsync(InstalledUpdates installed, UpdateFeed feed, IActivityLog log, Action<PendingUpdate> ready,
      Action<VelopackAsset, bool> install, CancellationToken cancellationToken)
   {
      using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      bool restart = false;
      CancellationTokenRegistration dialog = default;
      ////////////////////////////////////////////////////////////////////////////
      // Allow each step only while the pending update still owns the decision. //
      ////////////////////////////////////////////////////////////////////////////
      async Task<bool> Decide(UpdateOffer _, UpdateStep step)
      {
         if(step == UpdateStep.Restart)
         {
            lifetime.Token.ThrowIfCancellationRequested();
            ready(this);
            if(await _decision.Task.WaitAsync(lifetime.Token) is { } token)
            {
               restart = true;
               dialog = token.Register(lifetime.Cancel);
               log.Info("Updates · Restart approved for the verified download.");
            }
         }
         return true;
      }

      log.Info($"Updates · Downloading and verifying {Version} for installation on Quit.");
      UpdateResult outcome = UpdateResult.Unavailable;
      try
      {
         outcome = await installed.ApplyAsync(feed, _offer, Decide, asset => install(asset, restart), lifetime.Token);
         ReportHandoff(log, outcome, restart);
      }
      catch(UpdatePackageConflictException)
      {
         log.Error(UpdatePackageConflictException.Recovery);
         outcome = UpdateResult.PackageConflict;
      }
      catch(OperationCanceledException) when(lifetime.IsCancellationRequested)
      {
         outcome = UpdateResult.Deferred;
         log.Info("Updates · Automatic installation canceled.");
      }
      catch(Exception error) when(error is OperationCanceledException or HttpRequestException)
      {
         log.Warning("Updates · Could not reach the release service. The installed version is unchanged.");
      }
      catch(Exception)
      {
         log.Error("Updates · Could not verify or prepare the automatic update. The installed version is unchanged.");
      }
      finally
      {
         dialog.Dispose();
         _decision.TrySetCanceled(lifetime.Token);
         _outcome.SetResult(outcome);
      }
   }



   /// <summary>Distinguish a failed launch from a verified handoff on Quit or restart.</summary>
   private void ReportHandoff(IActivityLog log, UpdateResult outcome, bool restart)
   {
      if(outcome == UpdateResult.LaunchFailed)
      {
         log.Error(restart ? "Updates · Updater could not start for restart. Check again to retry."
            : "Updates · Updater could not start on Quit. Check again to retry.");
      }
      else
      {
         log.Info($"Updates · Verified {Version} handed to the updater {(restart ? "for restart" : "on Quit")}.");
      }
   }
}
