/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using KofTwentyTwo.AppKit.Logging;
using Velopack;
using Xunit.Abstractions;


namespace Unda22.UiTests;

/// <summary>Exercise the public feed and Windows trust without starting Setup, the player or the updater.</summary>
[Trait("Category", "Published")]
public sealed class PublishedUpdateTests(ITestOutputHelper output)
{
   private delegate Task UpdateExercise(InstalledUpdates client, UpdateFeed feed, FileActivityLog log, UpdateOffer offer,
      Action<VelopackAsset> intercept, CancellationToken token);



   /// <summary>Require the two separate AppKit decisions before accepting one restart handoff.</summary>
   [Fact]
   public Task ManualRestart() => CheckAsync(async (client, feed, log, offer, intercept, token) =>
   {
      var steps = new List<UpdateStep>();
      Task<bool> Approve(UpdateOffer received, UpdateStep step)
      {
         Assert.Equal(offer, received);
         steps.Add(step);
         return Task.FromResult(true);
      }

      var session = new UpdateSession(client, feed, log, Approve, asset =>
      {
         Assert.Equal([UpdateStep.Download, UpdateStep.Restart], steps);
         intercept(asset);
      });
      Assert.Equal(offer.Version, (await session.CheckAsync(token)).AvailableVersion);
      Assert.Null(await session.DownloadAndApplyAsync(cancellationToken: token));
      Assert.Equal(UpdateResult.Restarting, session.Outcome);
   });



   /// <summary>Keep the verified download after Later. Only Quit may hand it off, without a restart.</summary>
   [Fact]
   public Task AutomaticQuit() => CheckAsync(async (client, feed, log, offer, intercept, token) =>
   {
      var preferences = new UpdatePreferences(new PlayerSettings(), () => true);
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
      bool quit = false;
      Task<string?> check = preferences.CheckAtStartupAsync(client, feed, log, lifetime.Token, ready.SetResult, (asset, restart) =>
      {
         Assert.True(quit);
         Assert.False(restart);
         intercept(asset);
      });
      try
      {
         Assert.Same(ready.Task, await Task.WhenAny(ready.Task, check));
         PendingUpdate update = await ready.Task;
         Assert.Equal(offer.Version, update.Version);
         bool prompted = false;
         Assert.Equal(UpdateResult.Deferred, await update.RestartAsync((received, step) =>
         {
            Assert.False(prompted);
            prompted = true;
            Assert.Equal(offer, received);
            Assert.Equal(UpdateStep.Restart, step);
            return Task.FromResult(false);
         }, token));
         Assert.True(prompted);
         Assert.False(check.IsCompleted);
         lifetime.CancelAfter(TimeSpan.FromSeconds(6));
         quit = true;
         Assert.True(update.TryInstallOnQuit());
         Assert.Null(await check);
         Assert.False(update.TryInstallOnQuit());
      }
      finally
      {
         await lifetime.CancelAsync();
         await check;
      }
   });



   /// <summary>Bind the expected release to the verified build record and portable player.</summary>
   private static (string Id, string Channel, string Version, string Revision) ReadRelease(string files, string player)
   {
      using var document = JsonDocument.Parse(File.ReadAllBytes(Assert.Single(Directory.GetFiles(files, "*.build.json"))));
      JsonElement record = document.RootElement;
      JsonElement release = record.GetProperty("release");
      string id = release.GetProperty("Id").GetString()!;
      string channel = release.GetProperty("Channel").GetString()!;
      string version = release.GetProperty("Version").GetString()!;
      string revision = record.GetProperty("revision").GetString()!;
      Assert.False(record.GetProperty("dirty").GetBoolean());
      Assert.Equal($"{version}+{revision}", FileVersionInfo.GetVersionInfo(player).ProductVersion);
      return (id, channel, version, revision);
   }



   /// <summary>Use signed reference binaries with a simulated older version and a private package directory.</summary>
   private async Task CheckAsync(UpdateExercise exercise)
   {
      string root = Environment.GetEnvironmentVariable("UNDA22_VERIFIED_RELEASE") ?? throw new InvalidOperationException("Missing verified release.");
      Assert.True(Path.IsPathFullyQualified(root));
      string files = Path.Combine(root, "files");
      string player = Path.Combine(root, "player", "current", "Unda22.exe");
      string helper = Path.Combine(root, "player", "Update.exe");
      (string id, string channel, string version, string revision) = ReadRelease(files, player);
      CheckClient(root);
      string previous = channel switch
      {
         "stable" => "0.0.0",
         "dev" => "0.0.0-0",
         "nightly" => "0.0.0-nightly.20000101",
         _ => throw new InvalidDataException("Unknown update channel."),
      };
      DirectoryInfo scratch = Directory.CreateTempSubdirectory("unda22-feed-");
      try
      {
         var log = new FileActivityLog(scratch.FullName, "update");
         string packages = Path.Combine(scratch.FullName, "packages");
         var local = new UpdateInstallation(id, channel, previous, previous, false, player, helper, packages);
         var client = InstalledUpdates.Open(local, log);
         Assert.NotNull(client);
         using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
         using var feed = new UpdateFeed();
         var current = UpdateChannel.Installed(id, channel, version, portable: false, trusted: true);
         var older = UpdateChannel.Installed(id, channel, previous, portable: false, trusted: true);
         Assert.NotNull(current);
         Assert.NotNull(older);
         Assert.Null(await feed.FindAsync(current, timeout.Token));
         UpdateOffer? offer = await feed.FindAsync(older, timeout.Token);
         Assert.NotNull(offer);
         Assert.Equal(version, offer.Version);
         Assert.Equal(revision, offer.Revision);
         Assert.Equal(Digest(Path.Combine(root, "SHA256SUMS")), offer.ManifestHash);
         Assert.Equal(Digest(Path.Combine(files, $"{id}-{channel}-Setup.exe")), offer.SetupHash);
         string name = $"{id}-{version}-{channel}-full.nupkg";
         Assert.Equal(Digest(Path.Combine(files, name)), offer.PackageHash);

         var handoffs = new List<VelopackAsset>();
         await exercise(client, feed, log, offer, handoffs.Add, timeout.Token);
         CheckHandoff(local, offer, name, Assert.Single(handoffs));
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }



   /// <summary>Require the exact Velopack asset and independently read the bytes handed to the updater.</summary>
   private void CheckHandoff(UpdateInstallation local, UpdateOffer offer, string name, VelopackAsset asset)
   {
      Assert.Equal(local.Package, asset.PackageId);
      Assert.Equal(offer.Version, asset.Version.ToFullString());
      Assert.Equal(VelopackAssetType.Full, asset.Type);
      Assert.Equal(name, asset.FileName);
      Assert.Equal(offer.PackageHash, asset.SHA256);
      Assert.Equal(offer.PackageSize, asset.Size);
      string staged = Assert.Single(Directory.EnumerateFiles(local.Packages));
      Assert.Equal(name, Path.GetFileName(staged));
      Assert.Equal(offer.PackageHash, Digest(staged));
      output.WriteLine($"Intercepted {name} · {asset.Size} bytes · SHA256 {asset.SHA256}");
   }



   /// <summary>Separate source checks from proof that the published client handled signed bytes.</summary>
   private void CheckClient(string root)
   {
      string client = Digest(typeof(UpdateFeed).Assembly.Location);
      string published = Digest(Path.Combine(root, "player", "current", "Unda22.Core.dll"));
      string mode = string.Equals(client, published, StringComparison.Ordinal) ? "published" : "source";
      Assert.Equal(Environment.GetEnvironmentVariable("UNDA22_UPDATE_CLIENT"), mode);
      output.WriteLine($"Update client · {mode} · SHA256 {client}");
   }



   /// <summary>Hash the actual files separately from the network and installer readers.</summary>
   private static string Digest(string path)
   {
      using FileStream file = File.OpenRead(path);
      return Convert.ToHexString(SHA256.HashData(file));
   }
}
