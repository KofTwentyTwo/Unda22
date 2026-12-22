/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using KofTwentyTwo.AppKit.Logging;
using Velopack;
using Xunit.Abstractions;


namespace Unda22.UiTests;

/// <summary>Exercise the public feed and Windows trust. Only the explicit private rehearsal runs the updater.</summary>
[Trait("Category", "Published")]
public sealed partial class PublishedUpdateTests(ITestOutputHelper output)
{
   /// <summary>Keep the update scenario and its observations together.</summary>
   private delegate Task UpdateExercise(InstalledUpdates client, UpdateFeed feed, FileActivityLog log, UpdateOffer offer,
      Action<VelopackAsset> intercept, CancellationToken token);



   /// <summary>Interrupt a public download, then require fresh consent and one verified restart handoff.</summary>
   [Fact]
   public Task ManualRestart() => CheckAsync(async (client, feed, log, offer, intercept, token) =>
   {
      var steps = new List<UpdateStep>();
      //////////////////////////////////////////////////////////
      // Grant the decision required by the current scenario. //
      //////////////////////////////////////////////////////////
      Task<bool> Approve(UpdateOffer received, UpdateStep step)
      {
         Assert.Equal(offer, received);
         steps.Add(step);
         return Task.FromResult(true);
      }

      int launches = 0;
      var session = new UpdateSession(client, feed, log, Approve, asset =>
      {
         launches++;
         Assert.Equal([UpdateStep.Download, UpdateStep.Download, UpdateStep.Restart], steps);
         intercept(asset);
      });
      string transfers = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "transfer"));
      Assert.Equal(transfers, Path.TrimEndingDirectorySeparator(Path.GetTempPath()), ignoreCase: true);
      using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(token);
      var progress = new InterruptDownload(transfers, interrupted);
      Assert.Equal(offer.Version, (await session.CheckAsync(token)).AvailableVersion);
      Assert.NotNull(await session.DownloadAndApplyAsync(progress, interrupted.Token));
      token.ThrowIfCancellationRequested();
      Assert.True(interrupted.IsCancellationRequested);
      Assert.InRange(progress.BytesWritten, 1, offer.SetupSize - 1);
      Assert.Empty(Directory.EnumerateFiles(transfers, "*.part", SearchOption.AllDirectories));
      Assert.Empty(Directory.EnumerateFiles(transfers, "*.nupkg", SearchOption.AllDirectories));
      IReadOnlyList<string> activity = LogTail.Read(log.CurrentLogFilePath).Lines;
      Assert.EndsWith("[INFO] Updates · Update canceled.", activity[^1], StringComparison.Ordinal);
      Assert.Empty(LogTail.ErrorsOnly(activity));

      // The canceled offer cannot be replayed, even with a fresh token.
      Assert.NotNull(await session.DownloadAndApplyAsync(cancellationToken: token));
      Assert.Equal([UpdateStep.Download], steps);
      Assert.Equal(0, launches);
      output.WriteLine($"Canceled after {progress.BytesWritten} of {offer.SetupSize} bytes. No partial file, package or handoff.");

      Assert.Equal(offer.Version, (await session.CheckAsync(token)).AvailableVersion);
      Assert.Null(await session.DownloadAndApplyAsync(cancellationToken: token));
      Assert.Equal(UpdateResult.Restarting, session.Outcome);
      Assert.Equal(1, launches);
      Assert.Empty(Directory.EnumerateFiles(transfers, "*.part", SearchOption.AllDirectories));
   });



   /// <summary>Cancel synchronously on the first positive progress report, while the installer is still open.</summary>
   private sealed class InterruptDownload(string directory, CancellationTokenSource cancellation) : IProgress<int>
   {
      /// <summary>Track transferred bytes for the current exercise.</summary>
      public long BytesWritten { get; private set; }



      /// <summary>Record progress while the installer runs.</summary>
      public void Report(int value)
      {
         if(value is > 0 and < 100 && !cancellation.IsCancellationRequested)
         {
            // Windows can report the original length in a directory listing until the writer closes.
            string file = Assert.Single(Directory.EnumerateFiles(directory, "Unda22-*.part"));
            using var probe = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            BytesWritten = probe.Length;
            cancellation.Cancel();
         }
      }
   }



   /// <summary>Use the actual startup contract of the selected signed player.</summary>
   [Fact]
   public Task AutomaticQuit() => CheckAsync(StartupExercise);



   /// <summary>After Later, approve a restart of the same verified download. Intercept the helper launch.</summary>
   [Fact]
   public Task PreparedRestart() => CheckAsync(PendingExercise(approveRestart: true));



   /// <summary>After Quit, test recovery and replacement against an independently pinned private copy.</summary>
   [Fact]
   public Task RehearsePrivateApply()
   {
      Assert.Equal("published", Environment.GetEnvironmentVariable("UNDA22_UPDATE_CLIENT"));
      Assert.NotNull(Environment.GetEnvironmentVariable("UNDA22_PREVIOUS_RELEASE"));
      string? digest = Environment.GetEnvironmentVariable("UNDA22_PREVIOUS_ZIP_HASH");
      Assert.NotNull(digest);
      return CheckAsync(StartupExercise, digest);
   }



   /// <summary>Select the startup scenario supported by the installed build.</summary>
   private static UpdateExercise StartupExercise => typeof(UpdatePreferences).Assembly.GetType("Unda22.Core.PendingUpdate") is null
      ? OriginalQuitAsync : PendingExercise(approveRestart: false);



   /// <summary>Alpha 6 and the first Nightly expose a wait-for-Quit callback without an Install now action.</summary>
   private static async Task OriginalQuitAsync(InstalledUpdates client, UpdateFeed feed, FileActivityLog log, UpdateOffer offer,
      Action<VelopackAsset> intercept, CancellationToken token)
   {
      var preferences = new UpdatePreferences(new PlayerSettings(), () => true);
      MethodInfo method = typeof(UpdatePreferences).GetMethod(nameof(UpdatePreferences.CheckAtStartupAsync))
         ?? throw new MissingMethodException("Missing startup update contract.");
      OriginalStartup check = method.CreateDelegate<OriginalStartup>(preferences);
      var ready = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
      var quit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
      Task<string?> completion = check(client, feed, log, lifetime.Token, version =>
      {
         ready.SetResult(version);
         return quit.Task.WaitAsync(lifetime.Token);
      }, asset =>
      {
         Assert.True(quit.Task.IsCompletedSuccessfully);
         intercept(asset);
      });
      try
      {
         Assert.Same(ready.Task, await Task.WhenAny(ready.Task, completion));
         Assert.Equal(offer.Version, await ready.Task);
         Assert.False(completion.IsCompleted);
         lifetime.CancelAfter(TimeSpan.FromSeconds(6));
         quit.SetResult(true);
         Assert.Null(await completion);
      }
      finally
      {
         quit.TrySetResult(false);
         await completion;
      }
   }



   /// <summary>Preserve the startup state observed before the update.</summary>
   private delegate Task<string?> OriginalStartup(InstalledUpdates installed, UpdateFeed feed, FileActivityLog log,
      CancellationToken token, Func<string, Task<bool>> waitForQuit, Action<VelopackAsset> install);



   /// <summary>Both choices must leave one handoff, with the exact published offer and correct restart flag.</summary>
   private static UpdateExercise PendingExercise(bool approveRestart) => async (client, feed, log, offer, intercept, token) =>
   {
      var preferences = new UpdatePreferences(new PlayerSettings(), () => true);
      var ready = new TaskCompletionSource<PendingUpdate>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
      bool decided = false;
      Task<string?> check = preferences.CheckAtStartupAsync(client, feed, log, lifetime.Token, ready.SetResult, (asset, restart) =>
      {
         Assert.True(decided);
         Assert.Equal(approveRestart, restart);
         intercept(asset);
      });
      try
      {
         Assert.Same(ready.Task, await Task.WhenAny(ready.Task, check));
         PendingUpdate update = await ready.Task;
         Assert.Equal(offer.Version, update.Version);
         int prompts = 0;
         ////////////////////////////////////////////////
         // Respond to the current stage of the offer. //
         ////////////////////////////////////////////////
         Task<bool> Decide(UpdateOffer received, UpdateStep step)
         {
            Assert.False(decided);
            Assert.Equal(offer, received);
            Assert.Equal(UpdateStep.Restart, step);
            prompts++;
            decided = prompts == 2 && approveRestart;
            return Task.FromResult(decided);
         }

         Assert.Equal(UpdateResult.Deferred, await update.RestartAsync(Decide, token));
         Assert.Equal(1, prompts);
         Assert.False(check.IsCompleted);
         lifetime.CancelAfter(TimeSpan.FromSeconds(6));
         if(approveRestart)
         {
            Assert.Equal(UpdateResult.Restarting, await update.RestartAsync(Decide, token));
            Assert.Equal(2, prompts);
            Assert.Equal(UpdateResult.Deferred, await update.RestartAsync(Decide, token));
         }
         else
         {
            decided = true;
            Assert.True(update.TryInstallOnQuit());
         }
         Assert.Null(await check);
         Assert.False(update.TryInstallOnQuit());
      }
      finally
      {
         await lifetime.CancelAsync();
         await check;
      }
   };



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



   /// <summary>Use the earlier release's signed binaries when available. Keep writes in a private package directory.</summary>
   private async Task CheckAsync(UpdateExercise exercise, string? previousZipHash = null)
   {
      string root = Environment.GetEnvironmentVariable("UNDA22_VERIFIED_RELEASE") ?? throw new InvalidOperationException("Missing verified release.");
      Assert.True(Path.IsPathFullyQualified(root));
      string files = Path.Combine(root, "files");
      string player = Path.Combine(root, "player", "current", "Unda22.exe");
      (string id, string channel, string version, string revision) = ReadRelease(files, player);
      if(Environment.GetEnvironmentVariable("UNDA22_PLAYER_ZIP_HASH") is { Length: > 0 })
      {
         // Avoid downloading an update for an occupied channel. Check again immediately before each launch.
         LaunchTests.RequireIdleChannel(version);
      }
      DirectoryInfo scratch = Directory.CreateTempSubdirectory("unda22-feed-");
      try
      {
         var log = new FileActivityLog(scratch.FullName, "update");
         string packages = Path.Combine(scratch.FullName, "packages");
         UpdateInstallation local = ReferenceInstallation(root, id, channel, version, packages);
         var client = InstalledUpdates.Open(local, log);
         Assert.NotNull(client);
         using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
         using var feed = new UpdateFeed();
         var current = UpdateChannel.Installed(id, channel, version, portable: false, trusted: true);
         var older = UpdateChannel.Installed(id, channel, local.InstalledVersion, portable: false, trusted: true);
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
         if(previousZipHash is not null)
         {
            await ApplyInPrivateCopyAsync(scratch, local, root, previousZipHash, name, offer);
         }
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }



   /// <summary>Keep the previous client identity separate from the expected target and its checksums.</summary>
   private UpdateInstallation ReferenceInstallation(string target, string id, string channel, string version, string packages)
   {
      string? previous = Environment.GetEnvironmentVariable("UNDA22_PREVIOUS_RELEASE");
      string root = previous ?? target;
      string player = Path.Combine(root, "player", "current", "Unda22.exe");
      string helper = Path.Combine(root, "player", "Update.exe");
      CheckClient(root);
      string installed;
      if(previous is not null)
      {
         (string Id, string Channel, string Version, string Revision) source = ReadRelease(Path.Combine(root, "files"), player);
         Assert.Equal(id, source.Id);
         Assert.Equal(channel, source.Channel);
         installed = source.Version;
         Assert.True(SemanticVersion.Parse(installed) < SemanticVersion.Parse(version));
         Assert.Equal($"{installed}+{source.Revision}", FileVersionInfo.GetVersionInfo(typeof(UpdateFeed).Assembly.Location).ProductVersion);
         output.WriteLine($"Released client · {installed} at {source.Revision} to {version}");
      }
      else
      {
         installed = channel switch
         {
            "stable" => "0.0.0",
            "dev" => "0.0.0-alpha.0.1",
            "nightly" => "0.0.0-nightly.20000101",
            _ => throw new InvalidDataException("Unknown update channel."),
         };
         output.WriteLine($"Simulated older identity · {installed} to {version}");
      }
      return new UpdateInstallation(id, channel, installed, installed, false, player, helper, packages);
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
