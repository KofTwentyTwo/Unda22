/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using System.Security.Cryptography;
using KofTwentyTwo.AppKit.Secrets;
using KofTwentyTwo.AppKit.Updates;
using Velopack;
using Xunit.Abstractions;


namespace Unda22.Core.Tests;

/// <summary>Drive the real private update workflow up to the process boundary.</summary>
[SupportedOSPlatform("windows")]
public sealed class InstalledUpdatesTests : IDisposable
{
   private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("Unda22-check-");
   private readonly UpdateInstallation _local;
   private readonly TestRelease _server = new();
   private readonly UpdateFeed _feed;
   private readonly List<UpdateStep> _prompts = [];
   private readonly List<VelopackAsset> _launches = [];
   private readonly ITestOutputHelper _output;



   public InstalledUpdatesTests(ITestOutputHelper output)
   {
      _output = output;
      string app = Path.Combine(_root.FullName, "Unda22.exe");
      string helper = Path.Combine(_root.FullName, "Update.exe");
      File.WriteAllText(app, "player");
      File.WriteAllText(helper, "updater");
      _local = new UpdateInstallation("Unda22", "stable", "1.0.0", "1.0.0", false, app, helper, Path.Combine(_root.FullName, "packages"));
      _server.Bundle();
      _feed = new UpdateFeed(_server, _root.FullName);
   }



   public void Dispose()
   {
      _feed.Dispose();
      _server.Dispose();
      _root.Delete(recursive: true);
   }



   private InstalledUpdates Open() => InstalledUpdates.Open(_local, (_, _) => "publisher")!;



   private Task<bool> Accept(UpdateOffer offer, UpdateStep step)
   {
      Assert.Equal("1.1.0", offer.Version);
      Assert.Empty(_launches);
      _prompts.Add(step);
      return Task.FromResult(true);
   }



   private async Task<UpdateResult> Run(InstalledUpdates app, Func<UpdateOffer, UpdateStep, Task<bool>>? consent = null, CancellationToken token = default)
   {
      UpdateOffer? offer = await app.FindAsync(_feed, TestRelease.Credential, token);
      return offer is null ? UpdateResult.Current : await app.ApplyAsync(_feed, TestRelease.Credential, offer, consent ?? Accept, _launches.Add, token);
   }



   private void Unchanged()
   {
      Assert.Empty(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      Assert.False(Directory.Exists(_local.Packages));
   }



   [Fact]
   public async Task ChecksAreOptInAndNeverDownloadInTheBackground()
   {
      var settings = new PlayerSettings();
      var vault = new InMemorySecretVault();
      string path = Path.Combine(_root.FullName, "settings.json");
      var store = new KofTwentyTwo.AppKit.Settings.SettingsStore<PlayerSettings>(path, PlayerJsonContext.Default.PlayerSettings);
      var access = new UpdatePreferences(settings, vault, () => store.Save(settings));
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, default));
      Assert.True(access.Enable(TestRelease.Credential));
      Assert.True(store.Load().CheckForUpdatesOnStartup);
      Assert.DoesNotContain(TestRelease.Credential, File.ReadAllText(path), StringComparison.Ordinal);
      Assert.Equal(TestRelease.Credential, access.SavedToken());
      Assert.Null(await access.CheckAtStartupAsync(null, _feed, default));
      Assert.Equal(0, _server.Requests);

      Assert.Equal("1.1.0", await access.CheckAtStartupAsync(Open(), _feed, default));
      Assert.Equal(2, _server.Requests);
      _server.Status = System.Net.HttpStatusCode.Unauthorized;
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, default));
      Assert.True(access.Forget());
      Assert.False(store.Load().CheckForUpdatesOnStartup);
      settings.CheckForUpdatesOnStartup = true;
      Assert.Null(access.SavedToken());
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, default));
      Assert.Equal(3, _server.Requests);
      Unchanged();
   }



   [Fact]
   public async Task AppKitReportsUnsupportedAndCurrentWithoutOfferingADownload()
   {
      var unsupported = new UpdateSession(null, _feed, TestRelease.Credential);
      Assert.False(unsupported.IsSupported);
      Assert.Null(unsupported.CurrentVersion);
      Assert.NotNull((await unsupported.CheckAsync()).Error);
      Assert.Equal(0, _server.Requests);
      _server.Release["tag_name"] = "v1.0.0";
      var current = new UpdateSession(Open(), _feed, TestRelease.Credential);
      Assert.Equal(UpdateCheckResult.UpToDate, await current.CheckAsync());
      Assert.Equal(UpdateResult.Current, current.Outcome);
      Assert.NotNull(await current.DownloadAndApplyAsync());
      Unchanged();
   }



   [Fact]
   public async Task OnlyForegroundApprovalCanUseTheLatestOfferOnce()
   {
      var quiet = new UpdateSession(Open(), _feed, TestRelease.Credential);
      Assert.True((await quiet.CheckAsync()).IsUpdateAvailable);
      Assert.NotNull(await quiet.DownloadAndApplyAsync());
      var session = new UpdateSession(Open(), _feed, TestRelease.Credential, (_, _) => Task.FromResult(false), _launches.Add);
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
      Unchanged();
   }



   [Fact]
   public async Task RedactsFailuresAndDoesNotApplyChangedOffers()
   {
      var session = new UpdateSession(Open(), _feed, TestRelease.Credential, Accept, _launches.Add);
      Assert.True((await session.CheckAsync()).IsUpdateAvailable);
      _server.Release["draft"] = true;
      string? error = await session.DownloadAndApplyAsync();
      Assert.NotNull(error);
      Assert.DoesNotContain(TestRelease.Credential, error, StringComparison.Ordinal);
      Assert.Null(session.Outcome);
      Assert.Equal([UpdateStep.Download], _prompts);
      Unchanged();
   }



   [Fact]
   public async Task VaultErrorsAndCancellationStayOffline()
   {
      var settings = new PlayerSettings { CheckForUpdatesOnStartup = true };
      var access = new UpdatePreferences(settings, new FailingVault(), () => true);
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, default));
      Assert.False(access.Enable(TestRelease.Credential));
      Assert.False(settings.CheckForUpdatesOnStartup);
      Assert.False(access.Forget());
      var vault = new InMemorySecretVault();
      access = new UpdatePreferences(settings, vault, () => false);
      Assert.False(access.Enable(" "));
      Assert.False(access.Enable(TestRelease.Credential));
      Assert.False(settings.CheckForUpdatesOnStartup);
      settings.CheckForUpdatesOnStartup = true;
      Assert.Null(access.SavedToken());
      access = new UpdatePreferences(settings, vault, () => true);
      Assert.True(access.Enable(TestRelease.Credential));
      using var cancelled = new CancellationTokenSource();
      cancelled.Cancel();
      Assert.Null(await access.CheckAtStartupAsync(Open(), _feed, cancelled.Token));
      access = new UpdatePreferences(settings, vault, () => throw new IOException());
      Assert.False(access.Forget());
      settings.CheckForUpdatesOnStartup = true;
      Assert.Null(access.SavedToken());
      Assert.Equal(0, _server.Requests);
      Unchanged();
   }



   private sealed class FailingVault : ISecretVault
   {
      public void Store(string key, string secret) => throw new InvalidOperationException(secret);



      public string? TryRetrieve(string key) => throw new InvalidOperationException(TestRelease.Credential);



      public void Delete(string key) => throw new InvalidOperationException(TestRelease.Credential);
   }



   [Fact]
   public void DetectionIsLocalAndRequiresMatchingSignedBinaries()
   {
      Assert.Null(InstalledUpdates.Open(_local));
      Assert.Null(InstalledUpdates.Open(_local with { Portable = true }, (_, _) => throw new InvalidOperationException()));
      Assert.Null(InstalledUpdates.Open(_local with { InstalledVersion = "1.0.1" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local with { Helper = "" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local with { Channel = "dev" }, (_, _) => "publisher"));
      Assert.Null(InstalledUpdates.Open(_local, (file, _) => file.Name));
      Assert.NotNull(InstalledUpdates.Open(_local, (_, offline) => offline ? "publisher" : throw new InvalidOperationException()));
      Assert.Equal(0, _server.Requests);
      Unchanged();
   }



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



   [Fact]
   public async Task AlreadyCurrentNeedsNoPrompts()
   {
      _server.Release["tag_name"] = "v1.0.0";
      Assert.Equal(UpdateResult.Current, await Run(Open()));
      Assert.Empty(_prompts);
      Unchanged();
   }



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



   [Fact]
   public async Task SignedSetupWithMismatchedMetadataIsRemoved()
   {
      _server.Bundle("channel");
      await Assert.ThrowsAsync<InvalidDataException>(() => Run(Open()));
      Assert.Equal([UpdateStep.Download], _prompts);
      Unchanged();
   }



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



   private sealed class DownloadProgress : IProgress<int>
   {
      public int Percent { get; private set; } = -1;



      public void Report(int value)
      {
         Assert.InRange(value, Percent + 1, 100);
         Percent = value;
      }
   }



   private UpdateInstallation PrepareInstallation(string? run)
   {
      if(string.IsNullOrWhiteSpace(run))
      {
         return _local;
      }
      _server.DevelopmentPackage(run);
      return _local with { Package = "Unda22.dev", Channel = "dev", InstalledVersion = "0.0.0-0", BuildVersion = "0.0.0-0" };
   }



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
      Task<bool> Consent(UpdateOffer offer, UpdateStep step)
      {
         Assert.Equal(_prompts.Count == 0 ? UpdateStep.Download : UpdateStep.Restart, step);
         _prompts.Add(step);
         approved ??= offer;
         Assert.Equal(approved, offer);
         return Task.FromResult(true);
      }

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

      Task<UpdateResult?> Attempt() => AttemptAsync(new UpdateSession(app, _feed, TestRelease.Credential, Consent, Launch), local);

      Assert.Equal(UpdateResult.LaunchFailed, await Attempt());
      VelopackAsset first = Assert.Single(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      _prompts.Clear();
      using FileStream pinned = File.OpenRead(Path.Combine(local.Packages, first.FileName));
      Assert.Equal(UpdateResult.Restarting, await Attempt());
      Assert.Equal(2, setupChecks);
      Assert.Equal(2, _launches.Count);
      Assert.Equal(14, _server.Requests);
      Assert.Single(Directory.EnumerateFiles(local.Packages));
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
      Assert.NotNull(approved);
      _output.WriteLine($"Retried {approved.Version} {approved.SetupHash} {approved.PackageHash}");
   }



   [Fact]
   public async Task ExistingConflictingPackageIsNeverOverwritten()
   {
      string file = Path.Combine(Directory.CreateDirectory(_local.Packages).FullName, "Unda22-1.1.0-stable-full.nupkg");
      await File.WriteAllTextAsync(file, "changed");
      await Assert.ThrowsAsync<InvalidDataException>(() => Run(Open()));
      Assert.Equal("changed", await File.ReadAllTextAsync(file));
      Assert.Empty(_launches);
      Assert.Empty(_root.EnumerateFiles("*.part", SearchOption.AllDirectories));
   }
}
