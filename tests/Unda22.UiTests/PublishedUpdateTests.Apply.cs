/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using KofTwentyTwo.AppKit.Settings;


namespace Unda22.UiTests;

/// <summary>Validate installation after accepting a published update.</summary>
public sealed partial class PublishedUpdateTests
{
   /// <summary>Keep installation evidence under the rehearsal directory.</summary>
   private static string Rehearsal => Path.Combine(AppContext.BaseDirectory, "rehearsal");



   /// <summary>Check settings continuity across the update.</summary>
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
      string copy = Path.Combine(scratch.FullName, "portable");
      ExtractPinned(previous, previousZipHash, copy);

      string current = Path.Combine(copy, "current");
      string original = Path.Combine(previous, "player", "current");
      string helper = Path.Combine(copy, "Update.exe");
      Assert.Equal(Digest(local.Helper), Digest(helper));
      Assert.Equal(Digest(local.Player), Digest(Path.Combine(current, "Unda22.exe")));
      Assert.Equal(Digest(typeof(UpdateFeed).Assembly.Location), Digest(Path.Combine(current, "Unda22.Core.dll")));
      Assert.Equal(Digest(typeof(SettingsStore<>).Assembly.Location), Digest(Path.Combine(current, "KofTwentyTwo.AppKit.dll")));
      VerifyRuntime(original, current);
      string settingsHash = SavePreferences();
      CheckLabels(scratch, copy, previous, "before");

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
      foreach(string library in new[] { "Unda22.Core.dll", "KofTwentyTwo.AppKit.dll" })
      {
         File.Copy(Path.Combine(current, library), Path.Combine(Rehearsal, library));
      }
      output.WriteLine($"Updated private copy to {offer.Version} without restart. All {applied} runtime files match the release.");
      CheckLabels(scratch, copy, target, "after");
   }



   /// <summary>Inspect a single release and reopen it on the same profile without contacting the update feed.</summary>
   [Fact]
   public void MatchesPublishedPlayer()
   {
      Assert.Equal("published", Environment.GetEnvironmentVariable("UNDA22_UPDATE_CLIENT"));
      string release = Environment.GetEnvironmentVariable("UNDA22_VERIFIED_RELEASE") ?? throw new InvalidOperationException("Missing release.");
      string hash = Environment.GetEnvironmentVariable("UNDA22_PLAYER_ZIP_HASH") ?? throw new InvalidOperationException("Missing portable digest.");
      CheckClient(release);
      DirectoryInfo scratch = Directory.CreateTempSubdirectory("unda22-cold-");
      try
      {
         string copy = Path.Combine(scratch.FullName, "portable");
         ExtractPinned(release, hash, copy);
         VerifyRuntime(Path.Combine(release, "player", "current"), Path.Combine(copy, "current"));
         CheckPublishedPlayer(scratch, copy, release, "cold");
         CheckPublishedPlayer(scratch, copy, release, "reopen");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }



   /// <summary>Hold the same file open from the digest check through extraction.</summary>
   private static void ExtractPinned(string release, string hash, string copy)
   {
      string archive = Assert.Single(Directory.GetFiles(Path.Combine(release, "files"), "*-Portable.zip"));
      using FileStream source = File.OpenRead(archive);
      Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(source)));
      source.Position = 0;
      ZipFile.ExtractToDirectory(source, copy);
   }



   /// <summary>Only launch the portable player we just verified. Each stage must present its own two frames.</summary>
   private void CheckPublishedPlayer(DirectoryInfo scratch, string copy, string release, string stage)
   {
      Assert.True(File.Exists(Path.Combine(copy, ".portable")));
      string exe = Path.Combine(copy, "current", "Unda22.exe");
      string files = Path.Combine(release, "files");
      string version = ReadRelease(files, exe).Version;
      (string channel, string label) = LayoutTests.ReleaseIdentity(files);
      DirectoryInfo profile = scratch.CreateSubdirectory("player-profile");
      string settings = Path.Combine(profile.FullName, "settings.json");
      int prior = stage switch
      {
         "cold" or "before" => 0,
         "reopen" or "after" => 1,
         _ => throw new ArgumentOutOfRangeException(nameof(stage)),
      };
      if(prior == 0)
      {
         Assert.False(File.Exists(settings));
         File.WriteAllText(settings,
            """{"Volume":0,"CheckForUpdatesOnStartup":false,"SplashMilliseconds":10000}""");
      }

      CheckPlayerProfile(profile, settings, prior);
      ProcessStartInfo start = LaunchTests.IsolatedLaunch(exe, profile);
      LaunchTests.RunQuietPlayer(start, version, Distribution.Identity(version).DisplayName, window =>
      {
         using var player = Process.GetProcessById(window.Properties.ProcessId.Value);
         Assert.Equal(exe, player.MainModule?.FileName, ignoreCase: true);
         using var automation = new UIA3Automation();
         using var app = Application.Attach(window.Properties.ProcessId.Value);
         InstalledPlayerTests.SkipVerifiedSplash(window, label, profile, prior + 1);
         Assert.Equal(0, LaunchTests.Find(window, "Volume").AsSlider().Value);
         LaunchTests.Find(window, "Settings").AsButton().Invoke();
         LaunchTests.FindInPlayer(app, automation, "About").AsMenuItem().Invoke();
         InstalledPlayerTests.VerifyAbout(window, channel, label, profile, prior + 1);
      });
      CheckPlayerProfile(profile, settings, prior + 1);
      output.WriteLine($"Portable {stage} · {channel} · {label} · Splash and About matched. Both eclipse frames presented.");
   }



   /// <summary>The first launch cannot supply evidence for the upgraded player. Read only event counts.</summary>
   private static void CheckPlayerProfile(DirectoryInfo profile, string settings, int launches)
   {
      Assert.True(File.Exists(settings));
      PlayerSettings saved = new SettingsStore<PlayerSettings>(settings, PlayerJsonContext.Default.PlayerSettings).Load();
      Assert.Equal(0, saved.Volume);
      Assert.False(saved.CheckForUpdatesOnStartup);
      string[] events = [.. profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => File.ReadLines(file.FullName))];
      ///////////////////////////////////////////////////////////
      // Count the relevant events across the update boundary. //
      ///////////////////////////////////////////////////////////
      int Count(string message) => events.Count(line => line.Contains(message, StringComparison.Ordinal));
      Assert.Equal(launches, Count("Visuals · Blue Hour eclipse presented in the splash."));
      Assert.Equal(launches, Count("Visuals · Blue Hour eclipse presented in About."));
      Assert.Equal(0, Count("Transport · Starting"));
      Assert.Equal(0, Count("Updates · Evaluating startup check."));
   }



   /// <summary>Keep the default updater rehearsal usable without an interactive desktop.</summary>
   private void CheckLabels(DirectoryInfo scratch, string copy, string release, string stage)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_PLAYER_ZIP_HASH") is { Length: > 0 } hash)
      {
         // The initial copy came directly from the pinned ZIP. Prove the updater produced the pinned target too.
         if(stage is "after")
         {
            string reference = Path.Combine(scratch.FullName, "reference");
            ExtractPinned(release, hash, reference);
            VerifyRuntime(Path.Combine(reference, "current"), Path.Combine(copy, "current"));
         }
         CheckPublishedPlayer(scratch, copy, release, stage);
      }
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
      //////////////////////////////////////////////////////////////
      // Enumerate installation evidence for the current version. //
      //////////////////////////////////////////////////////////////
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
