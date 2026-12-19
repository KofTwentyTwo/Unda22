/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using System.Security.Cryptography;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Updates;
using Velopack;
using Xunit.Abstractions;


namespace Unda22.Core.Tests;

/// <summary>Drive the real private update workflow up to the process boundary.</summary>
[SupportedOSPlatform("windows")]
public sealed class InstalledUpdatesTests : IDisposable
{
   /// <summary>Limit fixture writes to a private directory.</summary>
   private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("Unda22-check-");



   /// <summary>Simulate the installed application and its package store.</summary>
   private readonly UpdateInstallation _local;



   /// <summary>Serve test releases without a network connection.</summary>
   private readonly TestRelease _server = new();



   /// <summary>Run production feed logic against the fixture.</summary>
   private readonly UpdateFeed _feed;



   /// <summary>Read the same severity and text that AppKit displays.</summary>
   private readonly FileActivityLog _log;



   /// <summary>Record consent steps in presentation order.</summary>
   private readonly List<UpdateStep> _prompts = [];



   /// <summary>Capture attempted installer handoffs.</summary>
   private readonly List<VelopackAsset> _launches = [];



   /// <summary>Attach verification details to the current test.</summary>
   private readonly ITestOutputHelper _output;



   /// <summary>Exercise update consent against an isolated installation.</summary>
   public InstalledUpdatesTests(ITestOutputHelper output)
   {
      _output = output;
      _log = new FileActivityLog(_root.FullName, "updates", time: new FixedClock());
      string app = Path.Combine(_root.FullName, "Unda22.exe");
      string helper = Path.Combine(_root.FullName, "Update.exe");
      File.WriteAllText(app, "player");
      File.WriteAllText(helper, "updater");
      _local = new UpdateInstallation("Unda22", "stable", "1.0.0", "1.0.0", false, app, helper, Path.Combine(_root.FullName, "packages"));
      _server.Bundle();
      _feed = new UpdateFeed(_server, _root.FullName);
   }



   /// <summary>Remove only the installation created for this test.</summary>
   public void Dispose()
   {
      _feed.Dispose();
      _server.Dispose();
      _root.Delete(recursive: true);
   }



   /// <summary>Keep the fixture in one daily log even if the suite crosses local midnight.</summary>
   private sealed class FixedClock : TimeProvider
   {
      /// <inheritdoc/>
      public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
   }



   /// <summary>Use AppKit’s actual file format and the same error filter as the activity window.</summary>
   private IReadOnlyList<string> Activity => LogTail.Read(_log.CurrentLogFilePath).Lines;



   /// <summary>Supply a consistent publisher without contacting a certificate service.</summary>
   private InstalledUpdates Open() => InstalledUpdates.Open(_local, (_, _) => "publisher")!;



   /// <summary>Record approval without launching any process.</summary>
   private UpdateSession ManualCheck() => new(Open(), _feed, _log, Accept, _launches.Add);



   /// <summary>Use a previously saved opt-in for checks that have already started.</summary>
   private static UpdatePreferences StartupChecks() => new(new PlayerSettings { CheckForUpdatesOnStartup = true }, () => true);



   /// <summary>Record which decision the installer requested before approving it.</summary>
   private Task<bool> Accept(UpdateOffer offer, UpdateStep step)
   {
      Assert.Equal("1.1.0", offer.Version);
      Assert.Empty(_launches);
      _prompts.Add(step);
      return Task.FromResult(true);
   }



   /// <summary>Run the check with a controllable consent callback and cancellation token.</summary>
   private async Task<UpdateResult> Run(InstalledUpdates app, Func<UpdateOffer, UpdateStep, Task<bool>>? consent = null, CancellationToken token = default)
   {
      UpdateOffer? offer = await app.FindAsync(_feed, token);
      return offer is null ? UpdateResult.Current : await app.ApplyAsync(_feed, offer, consent ?? Accept, _launches.Add, token);
   }



   /// <summary>Verify a declined or failed operation left the installation intact.</summary>
   private void Unchanged()
   {
      Assert.Empty(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      Assert.False(Directory.Exists(_local.Packages));
   }



   /// <summary>A ready installer needs a restart decision, never a second transfer.</summary>
   [Fact]
   public async Task InstallNowReusesVerifiedDownloadAndRestartsOnce()
   {
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      var restarts = new List<bool>();
      Task<string?> check = StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, ready.SetResult,
         (asset, restart) =>
         {
            restarts.Add(restart);
            _launches.Add(asset);
         });
      PendingUpdate update = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
      Assert.Equal("1.1.0", update.Version);
      _server.Interrupt = true;
      Assert.Equal(UpdateResult.Restarting, await update.RestartAsync(Accept, default));
      Assert.Null(await check);
      Assert.Equal([UpdateStep.Restart], _prompts);
      Assert.True(Assert.Single(restarts));
      Assert.Equal("1.1.0", Assert.Single(_launches).Version.ToFullString());
      Assert.False(update.TryInstallOnQuit());
      Assert.Empty(_root.EnumerateFiles("*.part"));
   }



   /// <summary>Closing the dialog without approving a restart leaves the download ready for Quit.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public async Task LaterOrDismissalPreservesInstallationOnQuit(bool dismiss)
   {
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      bool? relaunched = null;
      Task<string?> check = StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, ready.SetResult, (asset, restart) =>
      {
         relaunched = restart;
         _launches.Add(asset);
      });
      PendingUpdate update = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
      using var dialog = new CancellationTokenSource();
      int requests = _server.Requests;
      ////////////////////////////////////////////////////////
      // Choose a response for each stage of this scenario. //
      ////////////////////////////////////////////////////////
      Task<bool> Decide(UpdateOffer _, UpdateStep step)
      {
         Assert.Equal(UpdateStep.Restart, step);
         if(dismiss)
         {
            dialog.Cancel();
         }
         return Task.FromResult(dismiss);
      }
      Assert.Equal(UpdateResult.Deferred, await update.RestartAsync(Decide, dialog.Token));
      Assert.Equal(requests, _server.Requests);
      Assert.False(check.IsCompleted);
      Assert.Empty(_launches);
      Assert.Single(_root.EnumerateFiles("*.part"));
      Assert.True(update.TryInstallOnQuit());
      Assert.Null(await check);
      Assert.False(relaunched);
      Assert.Single(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part"));
   }



   /// <summary>Do not leave the player after a failed, canceled or withdrawn restart.</summary>
   [Theory]
   [InlineData("withdrawn", UpdateResult.Unavailable)]
   [InlineData("failed", UpdateResult.LaunchFailed)]
   [InlineData("canceled", UpdateResult.Deferred)]
   public async Task ReadyRestartReturnsFinalHandoffResult(string scenario, UpdateResult expected)
   {
      using var dialog = new CancellationTokenSource();
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      Task<string?> check = StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, ready.SetResult, (asset, _) =>
      {
         _launches.Add(asset);
         throw new IOException("private-path");
      });
      PendingUpdate update = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
      if(scenario is "withdrawn")
      {
         _server.Release["draft"] = true;
      }
      if(scenario is "canceled")
      {
         _server.OnRequest = dialog.Cancel;
      }

      Assert.Equal(expected, await update.RestartAsync(Accept, dialog.Token).WaitAsync(TimeSpan.FromSeconds(5)));
      Assert.Null(await check);
      Assert.Empty(_root.EnumerateFiles("*.part"));
      if(scenario is "failed")
      {
         Assert.Single(_launches);
         Assert.EndsWith("[ERROR] Updates · Updater could not start for restart. Check again to retry.",
            Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      }
      else
      {
         Unchanged();
      }
   }



   /// <summary>Keep automatic installation behind verification and an explicit exit.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public async Task AutomaticUpdatesVerifyBeforeQuitAndNeverForceARestart(bool quit)
   {
      var settings = new PlayerSettings();
      var access = new UpdatePreferences(settings, () => true);
      using var cancel = new CancellationTokenSource();
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      bool? relaunched = null;
      Task<string?> check = access.CheckAtStartupAsync(Open(), _feed, _log, cancel.Token, ready.SetResult, (asset, restart) =>
      {
         relaunched = restart;
         _launches.Add(asset);
      });
      PendingUpdate update = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
      Assert.Equal("1.1.0", update.Version);
      Assert.False(check.IsCompleted);
      Assert.Empty(_launches);
      Assert.False(Directory.Exists(_local.Packages));
      Assert.Single(_root.EnumerateFiles("*.part"));
      if(quit)
      {
         Assert.True(update.TryInstallOnQuit());
      }
      else
      {
         cancel.Cancel();
      }
      Assert.Null(await check);
      if(quit)
      {
         Assert.False(relaunched);
         Assert.Equal("Unda22", Assert.Single(_launches).PackageId);
      }
      else
      {
         Assert.False(update.TryInstallOnQuit());
         Assert.Equal(UpdateResult.Deferred, await update.RestartAsync(Accept, default));
         Assert.Empty(_prompts);
         Unchanged();
      }
   }



   /// <summary>A failed automatic launch stays visible in Errors only, even when the next Quit succeeds.</summary>
   [Fact]
   public async Task AutomaticLaunchFailureCanBeRetriedOnNextQuit()
   {
      UpdatePreferences access = StartupChecks();
      ////////////////////////////////////////////////////
      // Simulate an ordinary exit with an offer ready. //
      ////////////////////////////////////////////////////
      static void Quit(PendingUpdate update) => update.TryInstallOnQuit();
      await access.CheckAtStartupAsync(Open(), _feed, _log, default, Quit, (_, _) => throw new IOException("private-path"));
      Assert.EndsWith("[ERROR] Updates · Updater could not start on Quit. Check again to retry.",
         Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);

      await access.CheckAtStartupAsync(Open(), _feed, _log, default, Quit, (asset, _) => _launches.Add(asset));
      Assert.Equal("1.1.0", Assert.Single(_launches).Version.ToFullString());
      Assert.Single(LogTail.ErrorsOnly(Activity));
      Assert.DoesNotContain(Activity, entry => entry.Contains("private-path", StringComparison.Ordinal));
      Assert.Empty(_root.EnumerateFiles("*.part"));
   }



   /// <summary>Recheck after a long session. Neither a withdrawn build nor a different updater may install.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public async Task RejectedAutomaticUpdateIsReportedAndDiscardedOnQuit(bool withdrawn)
   {
      var app = InstalledUpdates.Open(_local, (file, offline) =>
         !offline && !withdrawn && string.Equals(file.Name, _local.Helper, StringComparison.Ordinal) ? "unexpected-publisher" : "publisher");
      Assert.NotNull(app);
      /////////////////////////////////////////////////
      // Inspect pending state at the point of exit. //
      /////////////////////////////////////////////////
      void Quit(PendingUpdate update)
      {
         if(withdrawn)
         {
            _server.Release["draft"] = true;
         }
         update.TryInstallOnQuit();
      }

      Assert.Null(await StartupChecks().CheckAtStartupAsync(app, _feed, _log, default, Quit, (asset, _) => _launches.Add(asset)));
      Assert.EndsWith("[ERROR] Updates · Could not verify or prepare the automatic update. The installed version is unchanged.",
         Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      Unchanged();
   }



   /// <summary>Opting out releases a verified download even when the listener never chooses Quit.</summary>
   [Fact]
   public async Task OptOutDiscardsWaitingPackageWithoutAnError()
   {
      using var cancel = new CancellationTokenSource();
      var settings = new PlayerSettings();
      string path = Path.Combine(_root.FullName, "settings.json");
      var store = new KofTwentyTwo.AppKit.Settings.SettingsStore<PlayerSettings>(path, PlayerJsonContext.Default.PlayerSettings);
      var access = new UpdatePreferences(settings, () => settings.TrySave(store.Save));
      var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      ////////////////////////////////////////////////////
      // Signal when the background check has an offer. //
      ////////////////////////////////////////////////////
      void Ready(PendingUpdate _) => ready.SetResult();
      Task<string?> pending = access.CheckAtStartupAsync(Open(), _feed, _log, cancel.Token, Ready, (asset, _) => _launches.Add(asset));
      await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
      Assert.Single(_root.EnumerateFiles("*.part"));
      cancel.Cancel();
      Assert.True(access.SetEnabled(false));
      Assert.Null(await pending.WaitAsync(TimeSpan.FromSeconds(5)));
      Assert.EndsWith("Updates · Automatic installation canceled.", Activity[^1], StringComparison.Ordinal);
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Unchanged();

      int requests = _server.Requests;
      var next = new UpdatePreferences(store.Load(), () => true);
      Assert.Null(await next.CheckAtStartupAsync(Open(), _feed, _log, default, Ready, (asset, _) => _launches.Add(asset)));
      Assert.Equal(requests, _server.Requests);
   }



   /// <summary>A network outage at Quit is recoverable and must not be mistaken for a rejected signature.</summary>
   [Fact]
   public async Task OfflineAtQuitDiscardsDownloadAndWarns()
   {
      //////////////////////////////////////////////////
      // Exercise the exit path with a pending offer. //
      //////////////////////////////////////////////////
      void Quit(PendingUpdate update)
      {
         _server.Status = System.Net.HttpStatusCode.ServiceUnavailable;
         update.TryInstallOnQuit();
      }

      Assert.Null(await StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, Quit, (asset, _) => _launches.Add(asset)));
      Assert.EndsWith("[WARN] Updates · Could not reach the release service. The installed version is unchanged.",
         Activity[^1], StringComparison.Ordinal);
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Unchanged();
   }



   /// <summary>Keep advisory discovery independent of staging.</summary>
   [Fact]
   public async Task AdvisoryChecksRespectOptOutAndNeverDownload()
   {
      var settings = new PlayerSettings { CheckForUpdatesOnStartup = false };
      string path = Path.Combine(_root.FullName, "settings.json");
      var store = new KofTwentyTwo.AppKit.Settings.SettingsStore<PlayerSettings>(path, PlayerJsonContext.Default.PlayerSettings);
      var access = new UpdatePreferences(settings, () => settings.TrySave(store.Save));
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, default));
      Assert.True(access.SetEnabled(true));
      Assert.True(store.Load().CheckForUpdatesOnStartup);
      Assert.Null(await access.CheckAtStartupAsync(null, _feed, _log, default));
      Assert.Equal(0, _server.Requests);
      Assert.Empty(Activity);

      Assert.Equal("1.1.0", await access.CheckAtStartupAsync(Open(), _feed, _log, default));
      Assert.Equal(2, _server.Requests);
      _server.Status = System.Net.HttpStatusCode.Unauthorized;
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, default));
      Assert.True(access.SetEnabled(false));
      Assert.False(store.Load().CheckForUpdatesOnStartup);
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, default));
      Assert.Equal(3, _server.Requests);
      Assert.Collection(Activity,
         entry => Assert.EndsWith("[INFO] Updates · Startup check found a newer release for review.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("[WARN] Updates · Startup check could not retrieve release information.", entry, StringComparison.Ordinal));
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Unchanged();
   }



   /// <summary>Keep the prompt closed when no eligible installer is available.</summary>
   [Fact]
   public async Task AppKitReportsUnsupportedAndCurrentWithoutOfferingADownload()
   {
      var unsupported = new UpdateSession(null, _feed, _log);
      Assert.False(unsupported.IsSupported);
      Assert.Null(unsupported.CurrentVersion);
      Assert.NotNull((await unsupported.CheckAsync()).Error);
      Assert.Equal(0, _server.Requests);
      _server.Release["tag_name"] = "v1.0.0";
      var current = new UpdateSession(Open(), _feed, _log);
      Assert.Equal(UpdateCheckResult.UpToDate, await current.CheckAsync());
      Assert.Equal(UpdateResult.Current, current.Outcome);
      Assert.EndsWith("[INFO] Updates · Startup check found no newer release.", Assert.Single(Activity), StringComparison.Ordinal);
      Assert.NotNull(await current.DownloadAndApplyAsync());
      Unchanged();
   }



   /// <summary>Tie consent to a single current foreground offer.</summary>
   [Fact]
   public async Task OnlyForegroundApprovalCanUseTheLatestOfferOnce()
   {
      var quiet = new UpdateSession(Open(), _feed, _log);
      Assert.True((await quiet.CheckAsync()).IsUpdateAvailable);
      Assert.NotNull(await quiet.DownloadAndApplyAsync());
      var session = new UpdateSession(Open(), _feed, _log, (_, _) => Task.FromResult(false), _launches.Add);
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      Assert.NotNull(await session.DownloadAndApplyAsync());
      Assert.Equal(UpdateResult.Deferred, session.Outcome);
      Assert.NotNull(await session.DownloadAndApplyAsync());
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      using var stopped = new CancellationTokenSource();
      stopped.Cancel();
      Assert.NotNull((await session.CheckAsync(stopped.Token)).Error);
      Assert.NotNull(await session.DownloadAndApplyAsync());
      Assert.Null(session.Outcome);
      Assert.Equal(6, _server.Requests);
      Assert.EndsWith("[INFO] Updates · Manual check canceled.", Activity[^1], StringComparison.Ordinal);
      Assert.Contains(Activity, entry => entry.EndsWith("Updates · Download postponed.", StringComparison.Ordinal));
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Unchanged();
   }



   /// <summary>Keep failure details private and reject a replaced offer.</summary>
   [Fact]
   public async Task RedactsFailuresAndDoesNotApplyChangedOffers()
   {
      UpdateSession session = ManualCheck();
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      _server.Release["draft"] = true;
      string? error = await session.DownloadAndApplyAsync();
      Assert.NotNull(error);
      Assert.Equal("Unda22 couldn’t verify the update.", error);
      Assert.Null(session.Outcome);
      Assert.EndsWith("Updates · Could not download or verify the update. Try again or use a signed offline installer.",
         Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      Assert.Equal([UpdateStep.Download], _prompts);
      Unchanged();
   }



   /// <summary>Only the caller can cancel a check. A timeout must remain visible as a failure.</summary>
   [Fact]
   public async Task DistinguishesTimeoutsFromListenerCancellationWithoutExposingDiagnostics()
   {
      using var cancel = new CancellationTokenSource();
      _server.OnRequest = () => throw new TaskCanceledException("private-path-and-token");
      UpdateSession session = ManualCheck();
      Assert.NotNull((await session.CheckAsync()).Error);
      cancel.Cancel();
      Assert.NotNull((await session.CheckAsync(cancel.Token)).Error);
      Assert.Collection(Activity,
         entry => Assert.EndsWith("[ERROR] Updates · Manual check could not retrieve release information.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("[INFO] Updates · Manual check canceled.", entry, StringComparison.Ordinal));
      Assert.Single(LogTail.ErrorsOnly(Activity));
      Assert.DoesNotContain(Activity, entry => entry.Contains("private-path-and-token", StringComparison.Ordinal));
      Assert.Equal(1, _server.Requests);
      Unchanged();
   }



   /// <summary>A foreground check can supersede a background response before it reaches Settings.</summary>
   [Fact]
   public async Task CanceledStartupCheckCannotAdvertiseAnOffer()
   {
      UpdatePreferences access = StartupChecks();
      using var cancel = new CancellationTokenSource();
      _server.OnRequest = cancel.Cancel;
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, cancel.Token));
      Assert.EndsWith("[INFO] Updates · Startup check canceled.", Assert.Single(Activity), StringComparison.Ordinal);
      Assert.Equal(1, _server.Requests);
      Unchanged();
   }



   /// <summary>Never let a trust error look like the latest version or include data from the failed check.</summary>
   [Fact]
   public async Task VerificationErrorsIncludeTheCheckTypeOnly()
   {
      var app = InstalledUpdates.Open(_local, (_, offline) => offline ? "publisher" : "untrusted-subject");
      Assert.NotNull(app);
      UpdatePreferences access = StartupChecks();
      Assert.Null(await access.CheckAtStartupAsync(app, _feed, _log, default));
      var session = new UpdateSession(app, _feed, _log, Accept, _launches.Add);
      Assert.NotNull((await session.CheckAsync()).Error);
      Assert.Collection(LogTail.ErrorsOnly(Activity),
         entry => Assert.EndsWith("[ERROR] Updates · Startup check failed verification.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("[ERROR] Updates · Manual check failed verification.", entry, StringComparison.Ordinal));
      Assert.Equal(2, Activity.Count);
      Assert.Equal(0, _server.Requests);
      Unchanged();
   }



   /// <summary>Closing the dialog cannot erase a failed trust check from Errors only.</summary>
   [Theory]
   [InlineData("Unda22.exe")]
   [InlineData(".part")]
   public async Task ConcurrentCancellationPreservesVerificationErrors(string suffix)
   {
      using var cancel = new CancellationTokenSource();
      var app = InstalledUpdates.Open(_local, (file, offline) =>
      {
         if(!offline && file.Name.EndsWith(suffix, StringComparison.Ordinal))
         {
            cancel.Cancel();
            throw new CryptographicException("untrusted-subject");
         }
         return "publisher";
      });
      var session = new UpdateSession(app, _feed, _log, Accept, _launches.Add);
      if((await session.CheckAsync(cancel.Token)).IsUpdateAvailable)
      {
         Assert.NotNull(await session.DownloadAndApplyAsync(cancellationToken: cancel.Token));
      }
      Assert.True(cancel.IsCancellationRequested);
      Assert.Single(LogTail.ErrorsOnly(Activity));
      Assert.DoesNotContain(Activity, entry => entry.Contains("untrusted-subject", StringComparison.Ordinal));
      Unchanged();
   }



   /// <summary>A listener who defers a verified restart can check again without seeing a failure.</summary>
   [Fact]
   public async Task RecordsRestartRefusalAndTheNextManualCheck()
   {
      var session = new UpdateSession(Open(), _feed, _log, (_, step) => Task.FromResult(step == UpdateStep.Download), _launches.Add);
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      Assert.NotNull(await session.DownloadAndApplyAsync());
      Assert.Equal(UpdateResult.Deferred, session.Outcome);
      _server.Release["tag_name"] = "v1.0.0";
      Assert.Equal(UpdateCheckResult.UpToDate, await session.CheckAsync());
      Assert.Collection(Activity,
         entry => Assert.EndsWith("Updates · Newer release found. Waiting for download consent.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("Updates · Download approved. Verifying the installer.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("Updates · Restart postponed.", entry, StringComparison.Ordinal),
         entry => Assert.EndsWith("Updates · Manual check found no newer release.", entry, StringComparison.Ordinal));
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Unchanged();
   }



   /// <summary>A canceled transfer must release its temporary file without producing a verification error.</summary>
   [Fact]
   public async Task CanceledTransferIsInformational()
   {
      using var cancel = new CancellationTokenSource();
      _server.AfterFirstWrite = cancel.Cancel;
      UpdateSession session = ManualCheck();
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      Assert.NotNull(await session.DownloadAndApplyAsync(cancellationToken: cancel.Token));
      Assert.EndsWith("[INFO] Updates · Update canceled.", Activity[^1], StringComparison.Ordinal);
      Assert.Empty(LogTail.ErrorsOnly(Activity));
      Assert.Equal([UpdateStep.Download], _prompts);
      Unchanged();
   }



   /// <summary>Avoid a network request when local preferences or cancellation prevent one.</summary>
   [Fact]
   public async Task PreferenceFailuresAndCancellationStayOffline()
   {
      var settings = new PlayerSettings();
      var access = new UpdatePreferences(settings, () => false);
      Assert.False(access.SetEnabled(true));
      Assert.False(settings.CheckForUpdatesOnStartup);
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, default));
      access = new UpdatePreferences(settings, () => true);
      Assert.True(access.SetEnabled(true));
      using var cancelled = new CancellationTokenSource();
      cancelled.Cancel();
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, _log, cancelled.Token));
      access = new UpdatePreferences(settings, () => throw new IOException());
      Assert.False(access.SetEnabled(false));
      Assert.False(settings.CheckForUpdatesOnStartup);
      Assert.Equal(0, _server.Requests);
      Unchanged();
   }



   /// <summary>Require local evidence of a supported signed installation.</summary>
   [Fact]
   public void DetectionIsLocalAndRequiresMatchingSignedBinaries()
   {
      Assert.Null(InstalledUpdates.Open(_local, _log));
      Assert.EndsWith("[WARN] Updates · Could not verify this installation. Installed update checks are off.", Assert.Single(Activity), StringComparison.Ordinal);
      Assert.Null(InstalledUpdates.Open(_local with { Portable = true }, (_, _) => throw new InvalidOperationException()));
      Assert.Null(InstalledUpdates.Open(_local with { InstalledVersion = "1.0.1" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local with { Helper = "" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local with { Channel = "dev" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local, (file, _) => file.Name));
      Assert.NotNull(InstalledUpdates.Open(_local, (_, offline) => offline ? "publisher" : throw new InvalidOperationException()));
      Assert.Equal(0, _server.Requests);
      Unchanged();
   }



   /// <summary>Leave startup checks free of package writes.</summary>
   [Theory]
   [InlineData(UpdateStep.Download)]
   [InlineData(UpdateStep.Restart)]
   public async Task DefersWithoutStagingForStartup(UpdateStep declined)
   {
      Assert.Equal(UpdateResult.Deferred, await Run(Open(), async (offer, step) =>
      {
         Assert.False(Directory.Exists(_local.Packages));
         Assert.Equal(step == UpdateStep.Restart ? 1 : 0, _root.EnumerateFiles("*.part").Count());
         return await Accept(offer, step) && step != declined;
      }));
      Assert.Equal(declined, _prompts.Last());
      Assert.Equal(declined == UpdateStep.Download ? 2 : 5, _server.Requests);
      Unchanged();
   }



   /// <summary>Avoid requesting consent with nothing to install.</summary>
   [Fact]
   public async Task AlreadyCurrentNeedsNoPrompts()
   {
      _server.Release["tag_name"] = "v1.0.0";
      Assert.Equal(UpdateResult.Current, await Run(Open()));
      Assert.Empty(_prompts);
      Unchanged();
   }



   /// <summary>Verify the installer receives precisely the approved bytes across retries.</summary>
   [Fact]
   public async Task HandsOffTheExactFullPackageOnConsentAndCanRetry()
   {
      for(int i = 0; i < 2; i++)
      {
         _prompts.Clear();
         _launches.Clear();
         Assert.Equal(UpdateResult.Restarting, await Run(Open()));
         Assert.Equal([UpdateStep.Download, UpdateStep.Restart], _prompts);
         VelopackAsset asset = Assert.Single(_launches);
         Assert.Equal("Unda22-1.1.0-stable-full.nupkg", asset.FileName);
         Assert.Equal("Unda22", asset.PackageId);
         Assert.Equal("1.1.0", asset.Version.ToFullString());
         Assert.Equal(VelopackAssetType.Full, asset.Type);
         FileInfo file = Assert.Single(new DirectoryInfo(_local.Packages).EnumerateFiles());
         Assert.Equal(asset.FileName, file.Name);
         Assert.Equal(asset.Size, file.Length);
         Assert.Equal(asset.SHA256, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file.FullName))));
         Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      }
   }



   /// <summary>Stop before handoff when the signing identity changes.</summary>
   [Theory]
   [InlineData("Unda22.exe", 0)]
   [InlineData(".part", 1)]
   [InlineData("Update.exe", 2)]
   public async Task ChangedPublisherAborts(string suffix, int expectedPrompts)
   {
      var app = InstalledUpdates.Open(_local, (file, offline) =>
         !offline && file.Name.EndsWith(suffix, StringComparison.Ordinal) ? "stranger" : "publisher");
      Assert.NotNull(app);
      await Assert.ThrowsAsync<CryptographicException>(() => Run(app));
      Assert.Equal(expectedPrompts, _prompts.Count);
      Unchanged();
   }



   /// <summary>Revalidate the offer after waiting for the restart decision.</summary>
   [Fact]
   public async Task WithdrawalDuringRestartDialogPreventsInstall()
   {
      await Assert.ThrowsAsync<InvalidDataException>(() => Run(Open(), (offer, step) =>
      {
         if(step == UpdateStep.Restart)
         {
            _server.Release["draft"] = true;
         }
         return Accept(offer, step);
      }));
      Unchanged();
   }



   /// <summary>Keep cancellation from exposing a staged package.</summary>
   [Fact]
   public async Task CancellingOnRestartDoesNotPublishThePackage()
   {
      using var cancel = new CancellationTokenSource();
      await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(Open(), (offer, step) =>
      {
         if(step == UpdateStep.Restart)
         {
            cancel.Cancel();
         }
         return Accept(offer, step);
      }, cancel.Token));
      Unchanged();
   }



   /// <summary>Clean up a setup file whose metadata does not match the offer.</summary>
   [Fact]
   public async Task SignedSetupWithMismatchedMetadataIsRemoved()
   {
      _server.Bundle("channel");
      await Assert.ThrowsAsync<InvalidDataException>(() => Run(Open()));
      Assert.Equal([UpdateStep.Download], _prompts);
      Unchanged();
   }



   /// <summary>Drive one install attempt with the selected test conditions.</summary>
   private static async Task<UpdateResult?> AttemptAsync(UpdateSession session, UpdateInstallation local)
   {
      Assert.True(session.IsSupported);
      Assert.Equal(local.InstalledVersion, session.CurrentVersion);
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      var progress = new DownloadProgress();
      string? error = await session.DownloadAndApplyAsync(progress);
      Assert.Equal(100, progress.Percent);
      Assert.Equal(session.Outcome == UpdateResult.LaunchFailed, error is not null);
      return session.Outcome;
   }



   /// <summary>Observe download progress without scheduling UI work.</summary>
   private sealed class DownloadProgress : IProgress<int>
   {
      /// <summary>Retain the most recent reported percentage.</summary>
      public int Percent { get; private set; } = -1;



      /// <summary>Record the progress reported by the download.</summary>
      public void Report(int value)
      {
         Assert.InRange(value, Percent + 1, 100);
         Percent = value;
      }
   }



   /// <summary>Prepare a local installation with controlled update inputs.</summary>
   private UpdateInstallation PrepareInstallation(string? run)
   {
      if(string.IsNullOrWhiteSpace(run))
      {
         return _local;
      }
      _server.DevelopmentPackage(run);
      return _local with { Package = "Unda22.dev", Channel = "dev", InstalledVersion = "0.0.0-alpha.0.1", BuildVersion = "0.0.0-alpha.0.1" };
   }



   /// <summary>Check the exact package presented for installation.</summary>
   private static void AssertHandoff(UpdateInstallation local, UpdateOffer approved, VelopackAsset asset)
   {
      Assert.Equal(local.Package, asset.PackageId);
      Assert.Equal($"{local.Package}-{approved.Version}-{local.Channel}-full.nupkg", asset.FileName);
      Assert.Equal(VelopackAssetType.Full, asset.Type);
      Assert.Equal(approved.Version, asset.Version.ToFullString());
      Assert.Equal(approved.PackageSize, asset.Size);
      Assert.Equal(approved.PackageHash, asset.SHA256);
      string target = Path.Combine(local.Packages, asset.FileName);
      using FileStream input = File.OpenRead(target);
      Assert.Equal(approved.PackageHash, Convert.ToHexString(SHA256.HashData(input)));
   }



   /// <summary>Use the packaged installer when supplied. Simulate Windows trust and process start only inside this fixture.</summary>
   [Fact]
   public async Task RetriesFailedHandoffWithFreshConsent()
   {
      string? run = Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE");
      bool rehearsal = !string.IsNullOrWhiteSpace(run);
      UpdateInstallation local = PrepareInstallation(run);
      int setupChecks = 0;
      var app = InstalledUpdates.Open(local, (file, offline) =>
      {
         if(file.Name.EndsWith(".part", StringComparison.Ordinal))
         {
            Assert.False(offline);
            if(rehearsal)
            {
               WindowsPublisherTests.AssertUnsigned(file);
            }
            ++setupChecks;
         }
         return "fixture publisher";
      });
      Assert.NotNull(app);
      UpdateOffer? approved = null;
      ////////////////////////////////////////////////////////////
      // Limit approval to the steps expected by this scenario. //
      ////////////////////////////////////////////////////////////
      Task<bool> Consent(UpdateOffer offer, UpdateStep step)
      {
         Assert.Equal(_prompts.Count == 0 ? UpdateStep.Download : UpdateStep.Restart, step);
         _prompts.Add(step);
         approved ??= offer;
         Assert.Equal(approved, offer);
         return Task.FromResult(true);
      }

      ////////////////////////////////////////////////////////////
      // Capture the handoff without starting a real installer. //
      ////////////////////////////////////////////////////////////
      void Launch(VelopackAsset asset)
      {
         Assert.Equal([UpdateStep.Download, UpdateStep.Restart], _prompts);
         Assert.NotNull(approved);
         AssertHandoff(local, approved, asset);
         _launches.Add(asset);
         if(_launches.Count == 1)
         {
            throw new IOException("The simulated updater could not start.");
         }
      }

      ////////////////////////////////////////////////////
      // Repeat the operation against the same fixture. //
      ////////////////////////////////////////////////////
      Task<UpdateResult?> Attempt() => AttemptAsync(new UpdateSession(app, _feed, _log, Consent, Launch), local);

      Assert.Equal(UpdateResult.LaunchFailed, await Attempt());
      VelopackAsset first = Assert.Single(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      _prompts.Clear();
      using FileStream pinned = File.OpenRead(Path.Combine(local.Packages, first.FileName));
      Assert.Equal(UpdateResult.Restarting, await Attempt());
      CheckRetryResult(local, setupChecks, approved);
   }



   /// <summary>Require a second verification and only one surviving staged package.</summary>
   private void CheckRetryResult(UpdateInstallation local, int setupChecks, UpdateOffer? approved)
   {
      AssertRetryActivity();
      Assert.Equal(2, setupChecks);
      Assert.Equal(2, _launches.Count);
      Assert.Equal(14, _server.Requests);
      Assert.Single(Directory.EnumerateFiles(local.Packages));
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      Assert.NotNull(approved);
      _output.WriteLine($"Retried {approved.Version} {approved.SetupHash} {approved.PackageHash}");
   }



   /// <summary>A damaged destination must not trigger a new installer download on every launch.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public async Task ConflictingPackageStopsBeforeDownload(bool automatic)
   {
      string file = Path.Combine(Directory.CreateDirectory(_local.Packages).FullName, "Unda22-1.1.0-stable-full.nupkg");
      await File.WriteAllTextAsync(file, "changed");
      if(automatic)
      {
         bool announced = false;
         /////////////////////////////////////////////////////////////
         // Observe the offer before installation becomes possible. //
         /////////////////////////////////////////////////////////////
         void Ready(PendingUpdate update)
         {
            announced = true;
            update.TryInstallOnQuit();
         }
         Assert.Null(await StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, Ready, (asset, _) => _launches.Add(asset)));
         Assert.False(announced);
      }
      else
      {
         UpdateSession session = ManualCheck();
         Assert.False((await session.CheckAsync()).IsUpdateAvailable);
         Assert.Equal(UpdateResult.PackageConflict, session.Outcome);
         Assert.Null(session.Offer);
         Assert.NotNull(await session.DownloadAndApplyAsync());
      }

      Assert.Equal(2, _server.Requests);
      Assert.Empty(_prompts);
      Assert.Empty(_launches);
      Assert.Equal("changed", await File.ReadAllTextAsync(file));
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      Assert.Contains("signed installer", Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      Assert.DoesNotContain(Activity, line => line.Contains(_root.FullName, StringComparison.Ordinal));
   }



   /// <summary>Detect a same-size change to a previously verified file before offering a retry.</summary>
   [Fact]
   public async Task DamagedRetryFailsUntilTheVerifiedPackageIsRestored()
   {
      Assert.Equal(UpdateResult.Restarting, await Run(Open()));
      string file = Path.Combine(_local.Packages, Assert.Single(_launches).FileName);
      byte[] bytes = await File.ReadAllBytesAsync(file);
      bytes[^1] ^= 1;
      await File.WriteAllBytesAsync(file, bytes);
      _launches.Clear();
      _prompts.Clear();
      UpdateSession session = ManualCheck();
      Assert.False((await session.CheckAsync()).IsUpdateAvailable);
      Assert.Equal(UpdateResult.PackageConflict, session.Outcome);
      Assert.Equal(bytes, await File.ReadAllBytesAsync(file));
      Assert.Empty(_prompts);
      Assert.Empty(_launches);

      bytes[^1] ^= 1;
      await File.WriteAllBytesAsync(file, bytes);
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      Assert.Null(await session.DownloadAndApplyAsync());
      Assert.Equal(UpdateResult.Restarting, session.Outcome);
      Assert.Equal([UpdateStep.Download, UpdateStep.Restart], _prompts);
      Assert.Single(_launches);
   }



   /// <summary>A non-file at the expected package name is never a usable download destination.</summary>
   [Fact]
   public async Task DirectoryAtPackagePathIsPreserved()
   {
      DirectoryInfo existing = Directory.CreateDirectory(Path.Combine(_local.Packages, "Unda22-1.1.0-stable-full.nupkg"));
      UpdateSession session = ManualCheck();
      Assert.False((await session.CheckAsync()).IsUpdateAvailable);
      Assert.Equal(UpdateResult.PackageConflict, session.Outcome);
      Assert.True(existing.Exists);
      Assert.Empty(existing.EnumerateFileSystemInfos());
      Assert.Empty(_launches);
   }



   /// <summary>Hold the final check even when the path was clear during discovery.</summary>
   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task ExistingConflictingPackageIsNeverOverwritten(bool automatic)
   {
      string file = Path.Combine(_local.Packages, "Unda22-1.1.0-stable-full.nupkg");
      /////////////////////////////////////////////////////////////
      // Answer the simulated confirmation for the current step. //
      /////////////////////////////////////////////////////////////
      async Task<bool> Approve(UpdateOffer offer, UpdateStep step)
      {
         if(step == UpdateStep.Restart)
         {
            Directory.CreateDirectory(_local.Packages);
            await File.WriteAllTextAsync(file, "changed");
         }
         return await Accept(offer, step);
      }

      if(automatic)
      {
         var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
         Task<string?> check = StartupChecks().CheckAtStartupAsync(Open(), _feed, _log, default, ready.SetResult, (asset, _) => _launches.Add(asset));
         PendingUpdate pending = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
         Assert.Equal(UpdateResult.PackageConflict, await pending.RestartAsync(Approve, default));
         Assert.Null(await check);
      }
      else
      {
         var session = new UpdateSession(Open(), _feed, _log, Approve, _launches.Add);
         Assert.True((await session.CheckAsync()).IsUpdateAvailable);
         Assert.NotNull(await session.DownloadAndApplyAsync());
         Assert.Equal(UpdateResult.PackageConflict, session.Outcome);
      }
      Assert.Contains("signed installer", Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      Assert.Equal("changed", await File.ReadAllTextAsync(file));
      Assert.Empty(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
   }



   /// <summary>Keep a failed launch visible through a retry, with separate approval for each attempt.</summary>
   private void AssertRetryActivity()
   {
      Assert.EndsWith("[ERROR] Updates · Updater could not start. Check again to retry.", Assert.Single(LogTail.ErrorsOnly(Activity)), StringComparison.Ordinal);
      Assert.DoesNotContain(Activity, entry => entry.Contains("simulated updater", StringComparison.Ordinal));
      Assert.EndsWith("[INFO] Updates · Verified package handed to the updater for restart.", Activity[^1], StringComparison.Ordinal);
      Assert.Equal(2, Activity.Count(line => line.EndsWith("[INFO] Updates · Restart approved. Rechecking the release.", StringComparison.Ordinal)));
   }
}
