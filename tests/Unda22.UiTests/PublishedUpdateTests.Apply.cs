/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using KofTwentyTwo.AppKit.Settings;


namespace Unda22.UiTests;

public sealed partial class PublishedUpdateTests
{
   private static string Rehearsal => Path.Combine(AppContext.BaseDirectory, "rehearsal");
   private static string Preferences => Path.Combine(Rehearsal, "settings.json");



   /// <summary>Write non-default choices with the earlier signed client in the private test folder.</summary>
   private static string SavePreferences()
   {
      Assert.False(Directory.Exists(Rehearsal));
      Directory.CreateDirectory(Rehearsal);
      var store = new SettingsStore<PlayerSettings>(Preferences, PlayerJsonContext.Default.PlayerSettings);
      Assert.True(store.Save(new PlayerSettings
      {
         Volume = 37,
         Bounds = new WindowBounds(-1240, 285, 560, 470),
         ReferenceRate = false,
         ShowNotes = false,
         Visual = PlayerScene.StereoVu,
         CheckForUpdatesOnStartup = false,
      }));
      return Digest(Preferences);
   }



   /// <summary>Load the previous settings in a second test process using the Core that Update.exe installed.</summary>
   [Fact]
   public void ReadsPreviousPreferences()
   {
      string target = Environment.GetEnvironmentVariable("UNDA22_VERIFIED_RELEASE") ?? throw new InvalidOperationException("Missing release.");
      CheckClient(target);
      Assert.Equal(Digest(Path.Combine(Rehearsal, "Unda22.Core.dll")), Digest(typeof(PlayerSettings).Assembly.Location));
      Assert.Equal(Digest(Path.Combine(target, "player", "current", "KofTwentyTwo.AppKit.dll")), Digest(typeof(SettingsStore<>).Assembly.Location));
      PlayerSettings settings = new SettingsStore<PlayerSettings>(Preferences, PlayerJsonContext.Default.PlayerSettings).Load();
      Assert.Equal(37, settings.Volume);
      Assert.Equal(new WindowBounds(-1240, 285, 560, 470), settings.Bounds);
      Assert.False(settings.ReferenceRate);
      Assert.False(settings.ShowNotes);
      Assert.Equal(PlayerScene.StereoVu, settings.Visual);
      Assert.False(settings.CheckForUpdatesOnStartup);
      output.WriteLine("Updated client restored volume, bounds, rate, DJ notes, VU and automatic update opt-out.");
   }



   /// <summary>Keep the real updater, its hooks and failure recovery inside a fresh portable tree.</summary>
   private async Task ApplyInPrivateCopyAsync(DirectoryInfo scratch, UpdateInstallation local, string target,
      string previousZipHash, string name, UpdateOffer offer)
   {
      string previous = Environment.GetEnvironmentVariable("UNDA22_PREVIOUS_RELEASE")!;
      string archive = Assert.Single(Directory.GetFiles(Path.Combine(previous, "files"), "*-Portable.zip"));
      string copy = Path.Combine(scratch.FullName, "portable");
      using(FileStream source = File.OpenRead(archive))
      {
         Assert.Equal(previousZipHash, Convert.ToHexString(SHA256.HashData(source)));
         source.Position = 0;
         ZipFile.ExtractToDirectory(source, copy);
      }

      string current = Path.Combine(copy, "current");
      string original = Path.Combine(previous, "player", "current");
      string helper = Path.Combine(copy, "Update.exe");
      Assert.Equal(Digest(local.Helper), Digest(helper));
      Assert.Equal(Digest(local.Player), Digest(Path.Combine(current, "Unda22.exe")));
      Assert.Equal(Digest(typeof(UpdateFeed).Assembly.Location), Digest(Path.Combine(current, "Unda22.Core.dll")));
      Assert.Equal(Digest(typeof(SettingsStore<>).Assembly.Location), Digest(Path.Combine(current, "KofTwentyTwo.AppKit.dll")));
      VerifyRuntime(original, current);
      string settingsHash = SavePreferences();
      CheckLabels(scratch, previous, "before");

      // Simulate a truncated file *after* the client has verified and handed off a good package.
      string package = Path.Combine(local.Packages, name);
      string broken = Path.Combine(scratch.FullName, "incomplete.nupkg");
      using FileStream payload = File.OpenRead(package);
      Assert.Equal(offer.PackageHash, Convert.ToHexString(SHA256.HashData(payload)));
      payload.Position = 0;
      byte[] prefix = new byte[4096];
      payload.ReadExactly(prefix);
      File.WriteAllBytes(broken, prefix);
      int rejected = await RunUpdaterAsync(copy, broken, Path.Combine(scratch.FullName, "rejected.log"));
      Assert.NotEqual(0, rejected);
      int kept = VerifyRuntime(original, current);
      Assert.Equal(settingsHash, Digest(Preferences));
      output.WriteLine($"Truncated package rejected with exit {rejected}. All {kept} previous files preserved.");

      Assert.Equal(0, await RunUpdaterAsync(copy, package, Path.Combine(scratch.FullName, "apply.log")));
      int applied = VerifyRuntime(Path.Combine(target, "player", "current"), current);
      Assert.True(File.Exists(Path.Combine(copy, ".portable")));
      Assert.Equal(Digest(local.Helper), Digest(helper));
      Assert.Equal(settingsHash, Digest(Preferences));
      File.Copy(Path.Combine(current, "Unda22.Core.dll"), Path.Combine(Rehearsal, "Unda22.Core.dll"));
      output.WriteLine($"Updated private copy to {offer.Version} without restart. All {applied} runtime files match the release.");
      CheckLabels(scratch, target, "after");
   }



   /// <summary>Keep the default updater rehearsal usable without an interactive desktop.</summary>
   private void CheckLabels(DirectoryInfo scratch, string release, string stage)
   {
      if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST")))
      {
         LayoutTests.CheckUpdateOverlays(output, scratch.FullName, release, Path.Combine(Rehearsal, stage));
      }
   }



   /// <summary>The portable marker suppresses installer registration and shortcut changes.</summary>
   private static async Task<int> RunUpdaterAsync(string copy, string package, string log)
   {
      Assert.True(File.Exists(Path.Combine(copy, ".portable")));
      var start = new ProcessStartInfo(Path.Combine(copy, "Update.exe"))
      {
         UseShellExecute = false,
         CreateNoWindow = true,
         WindowStyle = ProcessWindowStyle.Hidden,
         WorkingDirectory = copy,
         ArgumentList = { "--silent", "--rootDir", copy, "--log", log, "apply", "--norestart", "--package", package },
      };
      using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the private updater.");
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
      try
      {
         await process.WaitForExitAsync(timeout.Token);
      }
      catch(OperationCanceledException)
      {
         process.Kill(entireProcessTree: true);
         await process.WaitForExitAsync();
         throw;
      }
      return process.ExitCode;
   }



   /// <summary>Compare every relative path and SHA-256, including the version manifest and native libraries.</summary>
   private static int VerifyRuntime(string expected, string actual)
   {
      static string[] Files(string root) => [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
         .Select(file => Path.GetRelativePath(root, file)).Order(StringComparer.Ordinal)];

      string[] names = Files(expected);
      Assert.Equal(names, Files(actual), StringComparer.Ordinal);
      foreach(string file in names)
      {
         Assert.Equal(Digest(Path.Combine(expected, file)), Digest(Path.Combine(actual, file)));
      }
      return names.Length;
   }
}
