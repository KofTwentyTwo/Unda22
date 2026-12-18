/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using KofTwentyTwo.AppKit.Logging;
using Xunit.Abstractions;
using static Unda22.UiTests.LaunchTests;


namespace Unda22.UiTests;

/// <summary>Inspect the signed installed player on a test desktop without touching the listener's profile.</summary>
[Collection("Player desktop")]
public sealed class InstalledPlayerTests(ITestOutputHelper output)
{
   /// <summary>Use an independent release record for both labels. Never initiate a download or play music.</summary>
   [Fact]
   [Trait("Category", "Installed")]
   public void MatchesReleaseAcrossColdStartAndOptOut()
   {
      string exe = RequiredPath("UNDA22_INSTALLED_PLAYER");
      using var document = JsonDocument.Parse(File.ReadAllBytes(RequiredPath("UNDA22_BUILD_RECORD")));
      JsonElement record = document.RootElement;
      JsonElement release = record.GetProperty("release");
      string version = release.GetProperty("Version").GetString()!;
      string revision = record.GetProperty("revision").GetString()!;
      string channel = release.GetProperty("Channel").GetString()!;
      Assert.Matches("\\A[0-9a-f]{40}\\z", revision);
      Assert.False(record.GetProperty("dirty").GetBoolean());
      string label = $"Version {version}  ·  Build {revision[..9]} | Published {record.GetProperty("publishDate").GetString()}";
      Assert.Equal($"{version}+{revision}", FileVersionInfo.GetVersionInfo(exe).ProductVersion);
      string title = Distribution.Identity(version).DisplayName;
      Assert.Equal(title, release.GetProperty("Title").GetString());
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-installed-");
      try
      {
         VerifyInstallation(exe, record, profile);
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, """{"Volume":17,"CheckForUpdatesOnStartup":false}""");
         ProcessStartInfo start = IsolatedLaunch(exe, profile);
         Run(start, version, title, window => CheckFirstLaunch(window, channel, label, profile));
         CheckPreferences(file);
         Run(start, version, title, window => CheckSecondLaunch(window, profile));
         CheckPreferences(file);
         CheckActivity(profile);
         output.WriteLine($"Signed installation · {channel} · {label} · Splash and About matched. Both eclipse frames presented.");
         output.WriteLine("Two quiet launches. Device scans completed. Update and splash opt-outs and volume persisted.");
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Do not fall back to the development player or a portable copy.</summary>
   private static string RequiredPath(string name)
   {
      string path = Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Missing {name}.");
      Assert.True(Path.IsPathFullyQualified(path) && File.Exists(path), $"Expected an absolute file path for {name}.");
      return Path.GetFullPath(path);
   }



   /// <summary>Require matching Windows publishers and the declared channel before starting either process.</summary>
   private static void VerifyInstallation(string exe, JsonElement record, DirectoryInfo profile)
   {
      JsonElement release = record.GetProperty("release");
      var player = new FileInfo(exe);
      Assert.Equal("Unda22.exe", player.Name);
      Assert.Equal("current", player.Directory!.Name);
      string root = player.Directory.Parent!.FullName;
      Assert.False(File.Exists(Path.Combine(root, ".portable")), "Portable copies cannot verify installed updates.");
      string current = player.Directory.FullName;
      var package = XElement.Load(Path.Combine(current, "sq.version"));
      XNamespace ns = package.GetDefaultNamespace();
      XElement metadata = package.Elements(ns + "metadata").Single();
      string Field(string key) => metadata.Elements(ns + key).Single().Value;
      Assert.Equal(release.GetProperty("Id").GetString(), Field("id"));
      Assert.Equal(release.GetProperty("Channel").GetString(), Field("channel"));
      Assert.Equal(player.Name, Field("mainExe"));
      Assert.Equal(record.GetProperty("nativeHash").GetString(), Digest("unda22_engine.dll"));
      Assert.Equal(record.GetProperty("adapterHash").GetString(), Digest("unda22_player.dll"));
      var installation = new UpdateInstallation(Field("id"), Field("channel"), Field("version"), release.GetProperty("Version").GetString(),
         false, exe, Path.Combine(root, "Update.exe"), Path.Combine(root, "packages"));
      Assert.NotNull(InstalledUpdates.Open(installation, new FileActivityLog(profile.FullName, "discovery")));

      string Digest(string name)
      {
         using FileStream stream = File.OpenRead(Path.Combine(current, name));
         return Convert.ToHexString(SHA256.HashData(stream));
      }
   }



   /// <summary>Attach to the newly created process by ID. Never signal an already running copy.</summary>
   private static void Run(ProcessStartInfo start, string version, string title, Action<Window> inspect)
   {
      using var automation = new UIA3Automation();
      RequireIdleChannel(version);
      using Process process = Process.Start(start) ?? throw new InvalidOperationException("Installed player did not start.");
      try
      {
         using var app = Application.Attach(process.Id);
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(12)) ?? throw new InvalidOperationException("No installed player window.");
         Assert.Equal(title, window.Title);
         WindowsLifecycle.ShowForInspection(process, window.Properties.NativeWindowHandle.Value);
         inspect(window);
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Play", Find(window, "Transport").Name);
         Assert.Equal("Elapsed listening time 0:00:00", Find(window, "Elapsed").Name);
         Find(window, "Quit").AsButton().Invoke();
         Assert.True(process.WaitForExit(8000));
         Assert.Equal(0, process.ExitCode);
      }
      finally
      {
         if(!process.HasExited)
         {
            process.Kill();
            process.WaitForExit(5000);
         }
      }
   }



   /// <summary>Read the live splash before skipping it. Inspect support actions without opening any links.</summary>
   private static void CheckFirstLaunch(Window window, string channel, string label, DirectoryInfo profile)
   {
      CheckLabel(window, label);
      WaitForActivity(profile, "Visuals · Blue Hour eclipse presented in the splash.");
      Find(window, "SkipSplash").AsButton().Invoke();
      using var automation = new UIA3Automation();
      using var app = Application.Attach(window.Properties.ProcessId.Value);
      Button settings = Find(window, "Settings").AsButton();
      Slider volume = Find(window, "Volume").AsSlider();
      Assert.Equal(17, volume.Value);
      volume.Value = 26;
      settings.Invoke();
      foreach(string id in new[] { "ActivityLog", "Support", "Issues", "ReportIssue", "CheckUpdates", "AutomaticUpdates" })
      {
         Assert.True(FindInPlayer(app, automation, id).IsEnabled);
      }
      FindInPlayer(app, automation, "About").AsMenuItem().Invoke();
      Assert.Equal($"ABOUT UNDA22  ·  {channel.ToUpperInvariant()}", Find(window, "StartupStage").Name);
      CheckLabel(window, label);
      AutomationElement creator = Find(window, "AboutCreator");
      Assert.False(creator.IsOffscreen);
      Assert.Equal("Created by James Maes  ·  KofTwentyTwo", creator.Name);
      WaitForActivity(profile, "Visuals · Blue Hour eclipse presented in About.");
      Find(window, "CloseAbout").AsButton().Invoke();
      ChooseUpdatePreference(window, app, automation, "Turn on");
      WaitForActivity(profile, "Updates · Startup checks enabled.");
      ChooseUpdatePreference(window, app, automation, "Turn off");
      WaitForActivity(profile, "Updates · Startup checks disabled.");
      settings.Invoke();
      FindInPlayer(app, automation, "ShowSplash").Patterns.Toggle.Pattern.Toggle();
      WaitForActivity(profile, "Settings · Show splash at startup off.");
   }



   /// <summary>Require a visible label within the window on each overlay.</summary>
   private static void CheckLabel(Window window, string expected)
   {
      AutomationElement label = Find(window, "AboutVersionText");
      Assert.Equal(expected, label.Name.ReplaceLineEndings(" | "));
      Assert.False(label.IsOffscreen);
      Assert.True(window.BoundingRectangle.Contains(label.BoundingRectangle));
   }



   /// <summary>A real restart must read the saved opt-out and volume before any transport action.</summary>
   private static void CheckSecondLaunch(Window window, DirectoryInfo profile)
   {
      Assert.Equal(26, Find(window, "Volume").AsSlider().Value);
      Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("SkipSplash")));
      WaitForActivity(profile, "Updates · Automatic checks disabled.", count: 2);
      WaitForActivity(profile, " OUTPUT", count: 2);
   }



   /// <summary>Exercise the real consent dialog. Never check the feed or accept an installation.</summary>
   private static void ChooseUpdatePreference(Window window, Application app, UIA3Automation automation, string choice)
   {
      Find(window, "Settings").AsButton().Invoke();
      FindInPlayer(app, automation, "AutomaticUpdates").AsMenuItem().Invoke();
      AutomationElement action = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName(choice)),
         TimeSpan.FromSeconds(4), ignoreException: true).Result ?? throw new InvalidOperationException("Missing update choice " + choice);
      action.AsButton().Invoke();
   }



   /// <summary>Observe only fixed application messages. Do not copy device names into test failures.</summary>
   private static void WaitForActivity(DirectoryInfo profile, string text, int count = 1)
   {
      string[] entries = [];
      bool seen = Retry.WhileFalse(() =>
      {
         entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => LogTail.Read(file.FullName).Lines).ToArray();
         return entries.Count(line => line.Contains(text, StringComparison.Ordinal)) >= count;
      }, TimeSpan.FromSeconds(4), ignoreException: true).Success;
      int visuals = entries.Count(line => line.Contains("] Visuals · ", StringComparison.Ordinal));
      Assert.True(seen, $"Missing player activity {text} ({entries.Length} entries, {visuals} graphics events).");
   }



   /// <summary>Verify the player saved to the isolated folder after each normal Quit.</summary>
   private static void CheckPreferences(string file)
   {
      using var saved = JsonDocument.Parse(File.ReadAllBytes(file));
      Assert.False(saved.RootElement.GetProperty("ShowSplashScreen").GetBoolean());
      Assert.False(saved.RootElement.GetProperty("CheckForUpdatesOnStartup").GetBoolean());
      Assert.Equal(26, saved.RootElement.GetProperty("Volume").GetDouble());
   }



   /// <summary>Keep device details local. Assert only counts of known lifecycle events.</summary>
   private static void CheckActivity(DirectoryInfo profile)
   {
      string[] entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => File.ReadLines(file.FullName)).ToArray();
      int Count(string text) => entries.Count(line => line.Contains(text, StringComparison.Ordinal));
      Assert.Equal(1, Count("Startup · Showing the Blue Hour splash."));
      Assert.Equal(1, Count("About · Opening the credits."));
      Assert.Equal(2, Count("Startup · Discovering audio outputs and inputs."));
      Assert.Equal(0, Count("SCAN UNAVAILABLE"));
      Assert.Equal(2, entries.Count(line => line.Contains(" OUTPUT", StringComparison.Ordinal) && line.Contains(" INPUT", StringComparison.Ordinal)));
      Assert.Equal(2, Count("Updates · Installed application verified."));
      Assert.Equal(2, Count("Updates · Automatic checks disabled."));
      Assert.Equal(0, Count("Updates · Evaluating startup check."));
      Assert.Equal(0, Count("Transport · Starting"));
   }
}
