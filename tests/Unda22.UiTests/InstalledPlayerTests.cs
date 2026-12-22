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
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using Xunit.Abstractions;
using static Unda22.UiTests.LaunchTests;


namespace Unda22.UiTests;

/// <summary>Inspect the signed installed player on a test desktop without touching the listener's profile.</summary>
[Collection("Player desktop")]
public sealed class InstalledPlayerTests(ITestOutputHelper output)
{
   /// <summary>Exercise the installed player inside the test profile.</summary>
   private enum Check
   {
      /// <summary>Exercise first launch without network dependencies.</summary>
      Offline,



      /// <summary>Check for updates without changing startup consent.</summary>
      Manual,



      /// <summary>Verify automatic checks follow the saved preference.</summary>
      Startup,



      /// <summary>Verify recovery guidance when the audio adapter is missing.</summary>
      Recovery,



      /// <summary>Inspect the profile after reinstalling the player.</summary>
      Reinstall,
   }



   /// <summary>Use an independent release record for both labels. Never initiate a download or play music.</summary>
   [Fact]
   [Trait("Category", "Installed")]
   public Task MatchesReleaseAcrossColdStartAndOptOut() => CheckInstallationAsync(Check.Offline);



   /// <summary>Opt into the real channel check only on a verified, current installation.</summary>
   [Fact]
   [Trait("Category", "InstalledFeed")]
   public Task ManualCheckPreservesStartupOptOut() => CheckInstallationAsync(Check.Manual);



   /// <summary>Start with real defaults, opt out, then restore automatic checks through the player.</summary>
   [Fact]
   [Trait("Category", "InstalledStartup")]
   public Task AutomaticChecksFollowSavedConsent() => CheckInstallationAsync(Check.Startup);



   /// <summary>Use an unused channel on a test account. The operator uninstalls and reinstalls between invocations.</summary>
   [Fact]
   [Trait("Category", "Reinstall")]
   public Task RetainsPreferencesAcrossReinstall()
   {
      string expected = Environment.GetEnvironmentVariable("UNDA22_REINSTALL_PROFILE")
         ?? throw new InvalidOperationException("Specify new or the original test settings SHA-256.");
      Assert.Matches("\\A(new|[0-9A-F]{64})\\z", expected);
      return CheckInstallationAsync(Check.Reinstall, expected);
   }



   /// <summary>Observe a disposable signed installation prepared by the operator. Never move or alter installed files.</summary>
   [Fact]
   [Trait("Category", "InstalledRecovery")]
   public Task ExplainsMissingAdapterInSignedInstallation() => CheckInstallationAsync(Check.Recovery);



   /// <summary>Compare the live installation with the expected release.</summary>
   private async Task CheckInstallationAsync(Check check, string? retention = null)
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
         VerifyInstallation(exe, record, profile, check == Check.Recovery);
         if(check == Check.Recovery)
         {
            InspectRecovery(exe, version, title, profile);
            return;
         }
         if(check == Check.Reinstall)
         {
            Assert.NotNull(retention);
            CheckRetainedProfile(exe, version, channel, label, profile, retention);
            return;
         }
         if(check == Check.Startup)
         {
            await CheckStartupAsync(exe, version, title, release, label, profile);
            Assert.Equal($"{version}+{revision}", FileVersionInfo.GetVersionInfo(exe).ProductVersion);
            return;
         }
         CheckColdStart(exe, version, title, channel, label, profile, check == Check.Manual);
         Assert.Equal($"{version}+{revision}", FileVersionInfo.GetVersionInfo(exe).ProductVersion);
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Start offline with a known volume. The manual feed trial checks only on the second launch.</summary>
   private void CheckColdStart(string exe, string version, string title, string channel, string label, DirectoryInfo profile, bool checkFeed)
   {
      string file = Path.Combine(profile.FullName, "settings.json");
      File.WriteAllText(file, """{"Volume":17,"CheckForUpdatesOnStartup":false}""");
      ProcessStartInfo start = IsolatedLaunch(exe, profile);
      RunQuietPlayer(start, version, title, window => CheckFirstLaunch(window, channel, label, profile));
      CheckPreferences(file);
      RunQuietPlayer(start, version, title, window =>
      {
         CheckSecondLaunch(window, profile);
         if(checkFeed)
         {
            CheckCurrentRelease(window, profile);
         }
      });
      CheckPreferences(file);
      CheckActivity(profile, checkFeed);
      output.WriteLine($"Signed installation · {channel} · {label} · Splash and About matched. Both eclipse frames presented.");
      output.WriteLine("Two quiet launches. Device scans completed. Update and splash opt-outs and volume persisted.");
   }



   /// <summary>Refuse a pending upgrade before launch. Never quit into a newly discovered automatic update.</summary>
   private async Task CheckStartupAsync(string exe, string version, string title, JsonElement release, string label, DirectoryInfo profile)
   {
      var channel = UpdateChannel.Installed(release.GetProperty("Id").GetString(), release.GetProperty("Channel").GetString(), version,
         portable: false, trusted: true);
      Assert.NotNull(channel);
      using var feed = new UpdateFeed();
      string file = Path.Combine(profile.FullName, "settings.json");
      Assert.False(Path.Exists(file));
      ProcessStartInfo start = IsolatedLaunch(exe, profile);
      for(int launch = 1; launch <= 3; launch++)
      {
         bool enabled = launch != 2;
         if(enabled)
         {
            Assert.Null(await feed.FindAsync(channel, CancellationToken.None));
         }
         RunQuietPlayer(start, version, title, window =>
         {
            SkipVerifiedSplash(window, label, profile, launch);
            WaitForActivity(profile, "Updates · Installed application verified.", launch);
            if(enabled)
            {
               WaitForActivity(profile, "Updates · Startup check found no newer release.", launch == 1 ? 1 : 2, seconds: 15);
            }
            else
            {
               WaitForActivity(profile, "Updates · Automatic checks disabled.");
            }
            if(launch < 3)
            {
               using var automation = new UIA3Automation();
               using var app = Application.Attach(window.Properties.ProcessId.Value);
               ChooseUpdatePreference(window, app, automation, enabled ? "Turn off" : "Turn on");
               WaitForActivity(profile, enabled ? "Updates · Startup checks disabled." : "Updates · Startup checks enabled.");
            }
         });
         using var saved = JsonDocument.Parse(File.ReadAllBytes(file));
         Assert.Equal(launch != 1, saved.RootElement.GetProperty("CheckForUpdatesOnStartup").GetBoolean());
         CheckStartupActivity(profile, launch);
      }
      output.WriteLine($"Signed {version} · Startup checked once, skipped after opt-out and checked once after re-enabling.");
   }



   /// <summary>Count fixed messages after each complete exit so a later launch cannot mask a duplicate or missing check.</summary>
   private static void CheckStartupActivity(DirectoryInfo profile, int launch)
   {
      string[] entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => File.ReadLines(file.FullName)).ToArray();
      ////////////////////////////////////////////
      // Count matching events across launches. //
      ////////////////////////////////////////////
      int Count(string text) => entries.Count(line => line.Contains(text, StringComparison.Ordinal));
      int checks = launch == 3 ? 2 : 1;
      Assert.Equal(launch, Count("Updates · Installed application verified."));
      Assert.Equal(checks, Count("Updates · Evaluating startup check."));
      Assert.Equal(checks, Count("Updates · Startup check found no newer release."));
      Assert.Equal(launch == 1 ? 0 : 1, Count("Updates · Automatic checks disabled."));
      Assert.Equal(0, Count("Updates · Opened manual check."));
      Assert.Equal(0, Count("Updates · Startup check found a newer release"));
      Assert.Equal(0, Count("Updates · Downloading"));
      Assert.Equal(0, Count("Updates · Restart approved"));
      Assert.Equal(0, Count("Transport · Starting"));
   }



   /// <summary>Accept only the current-version result. Never press a download or restart button.</summary>
   private static void CheckCurrentRelease(Window window, DirectoryInfo profile)
   {
      using var automation = new UIA3Automation();
      using var app = Application.Attach(window.Properties.ProcessId.Value);
      using var process = Process.GetProcessById(window.Properties.ProcessId.Value);
      var icon = new WindowsLifecycle(process);
      icon.WaitForIcon(present: true);
      HidePlayer(process, window);
      icon.ClickTray(WindowsLifecycle.TrayGesture.ContextMenu);
      AutomationElement command = Retry.WhileNull(() => automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(process.Id))
         .Select(view => view.FindFirstDescendant(cf => cf.ByName("Check for updates…")))
         .FirstOrDefault(item => item is not null && !item.IsOffscreen), TimeSpan.FromSeconds(6), ignoreException: true).Result
         ?? throw new InvalidOperationException("Missing tray update command.");
      Assert.True(command.IsEnabled);
      command.Patterns.Invoke.Pattern.Invoke();
      DismissCurrentResult(window, profile, 1);

      Find(window, "Settings").AsButton().Invoke();
      MenuItem settings = FindInPlayer(app, automation, "CheckUpdates").AsMenuItem();
      Assert.True(Retry.WhileFalse(() => settings.IsEnabled, TimeSpan.FromSeconds(3)).Success);
      settings.Invoke();
      DismissCurrentResult(window, profile, 2);
   }



   /// <summary>Blank controls and focus outlines alone must never pass the paint check.</summary>
   [Fact]
   public void RejectsBlankUpdateControls()
   {
      using var bitmap = new System.Drawing.Bitmap(120, 32);
      using(var graphics = System.Drawing.Graphics.FromImage(bitmap))
      {
         graphics.Clear(System.Drawing.Color.Black);
         graphics.DrawRectangle(System.Drawing.Pens.White, 1, 1, 117, 29);
      }
      Assert.False(HasTextEdges(bitmap));
   }



   /// <summary>Read bounds and pixels at the same physical scale without changing other tests.</summary>
   private static bool HasPaintedText(Window window, AutomationElement element)
   {
      const int PerMonitorAwareV2 = -4;
      nint previous = WindowsLifecycle.SetThreadDpiAwarenessContext(PerMonitorAwareV2);
      Assert.NotEqual(0, previous);
      try
      {
         return InspectPixels(window, element);
      }
      finally
      {
         Assert.NotEqual(0, WindowsLifecycle.SetThreadDpiAwarenessContext(previous));
      }
   }



   /// <summary>Sample only the requested control inside the test window.</summary>
   private static bool InspectPixels(Window window, AutomationElement element)
   {
      System.Drawing.Rectangle bounds = element.BoundingRectangle;
      if(element.IsOffscreen || bounds.Width < 12 || bounds.Height < 6 || !window.BoundingRectangle.Contains(bounds))
      {
         return false;
      }
      using FlaUI.Core.Capturing.CaptureImage capture = FlaUI.Core.Capturing.Capture.Rectangle(bounds);
      return HasTextEdges(capture.Bitmap);
   }



   /// <summary>Require several high-contrast edges on multiple interior rows in either theme.</summary>
   private static bool HasTextEdges(System.Drawing.Bitmap bitmap)
   {
      int rows = 0;
      for(int y = bitmap.Height / 3; y < bitmap.Height * 2 / 3; y++)
      {
         int edges = 0;
         int previous = 0;
         for(int x = bitmap.Width / 8; x < bitmap.Width * 7 / 8; x++)
         {
            System.Drawing.Color color = bitmap.GetPixel(x, y);
            int brightness = (color.R + 2 * color.G + color.B) / 4;
            if(x > bitmap.Width / 8 && Math.Abs(brightness - previous) >= 40)
            {
               edges++;
            }
            previous = brightness;
         }
         if(edges >= 6 && ++rows >= 2)
         {
            return true;
         }
      }
      return false;
   }



   /// <summary>Require a usable result in the original window after each manual check.</summary>
   private static void DismissCurrentResult(Window window, DirectoryInfo profile, int occurrence)
   {
      WaitForActivity(profile, "Updates · Opened manual check.", occurrence);
      AutomationElement done = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName("Done")),
         TimeSpan.FromSeconds(45), ignoreException: true).Result ?? throw new InvalidOperationException("No manual update result.");
      Assert.False(done.IsOffscreen);
      Assert.True(done.IsEnabled);
      Assert.NotNull(window.FindFirstDescendant(cf => cf.ByName("You’re up to date")));
      AutomationElement message = Assert.IsAssignableFrom<AutomationElement>(
         window.FindFirstDescendant(cf => cf.ByName("There’s no newer release for this channel.")));
      Assert.True(Retry.WhileFalse(() => HasPaintedText(window, message) && HasPaintedText(window, done),
         TimeSpan.FromSeconds(3)).Success, $"Manual check {occurrence} exposed controls without visible message or button text.");
      Assert.Null(window.FindFirstDescendant(cf => cf.ByName("Download")));
      Assert.Null(window.FindFirstDescendant(cf => cf.ByName("Restart and install")));
      done.AsButton().Invoke();
      Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByName("Done")) is null,
         TimeSpan.FromSeconds(4), ignoreException: true).Success);
   }



   /// <summary>Use the default profile on both sides of removal. Never delete or replace an existing profile.</summary>
   private void CheckRetainedProfile(string exe, string version, string channel, string label, DirectoryInfo scratch, string expected)
   {
      RequireIdleChannel(version);
      AppInfo product = Distribution.Identity(version);
      Assert.True(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(product.DataDirectoryVariable)), "Remove the profile override.");
      var paths = new AppPaths(product);
      var profile = new DirectoryInfo(paths.DataRoot);
      var start = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
      if(expected is "new")
      {
         Assert.False(profile.Exists, "The channel already has a profile. Use a fresh test account.");
         // Move the seed as a unit so a concurrent launch cannot have its preferences overwritten.
         DirectoryInfo seed = scratch.CreateSubdirectory("seed");
         File.WriteAllText(Path.Combine(seed.FullName, "settings.json"), """{"Volume":17,"CheckForUpdatesOnStartup":false}""");
         Directory.Move(seed.FullName, profile.FullName);
         RunQuietPlayer(start, version, product.DisplayName, window => CheckFirstLaunch(window, channel, label, profile));
         CheckPreferences(paths.SettingsFile);
         output.WriteLine($"Prepared {channel} · {label} · Settings SHA-256 {SettingsHash()}");
         return;
      }

      Assert.True(profile.Exists, "The ordinary profile did not survive removal.");
      Assert.False(profile.Attributes.HasFlag(FileAttributes.ReparsePoint));
      Assert.False(File.GetAttributes(paths.SettingsFile).HasFlag(FileAttributes.ReparsePoint));
      Assert.Equal(expected, SettingsHash());
      CheckPreferences(paths.SettingsFile);
      int previous = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => File.ReadLines(file.FullName))
         .Count(line => line.Contains("Updates · Automatic checks disabled.", StringComparison.Ordinal));
      RunQuietPlayer(start, version, product.DisplayName, window => CheckSecondLaunch(window, profile, previous + 1));
      CheckPreferences(paths.SettingsFile);
      output.WriteLine($"Reinstalled {channel} · {label} · Original settings matched. Volume 26, splash off, startup checks off.");

      ///////////////////////////////////////////////////////////////
      // Detect settings changes without recording private values. //
      ///////////////////////////////////////////////////////////////
      string SettingsHash() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(paths.SettingsFile)));
   }



   /// <summary>Do not fall back to the development player or a portable copy.</summary>
   private static string RequiredPath(string name)
   {
      string path = Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Missing {name}.");
      Assert.True(Path.IsPathFullyQualified(path) && File.Exists(path), $"Expected an absolute file path for {name}.");
      return Path.GetFullPath(path);
   }



   /// <summary>Require matching Windows publishers and the declared channel before starting either process.</summary>
   private static void VerifyInstallation(string exe, JsonElement record, DirectoryInfo profile, bool missingAdapter)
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
      ////////////////////////////////////////////////////////
      // Read a named field from the installation evidence. //
      ////////////////////////////////////////////////////////
      string Field(string key) => metadata.Elements(ns + key).Single().Value;
      Assert.Equal(release.GetProperty("Id").GetString(), Field("id"));
      Assert.Equal(release.GetProperty("Channel").GetString(), Field("channel"));
      Assert.Equal(player.Name, Field("mainExe"));
      Assert.Equal(record.GetProperty("nativeHash").GetString(), Digest("unda22_engine.dll"));
      if(missingAdapter)
      {
         Assert.False(Path.Exists(Path.Combine(current, "unda22_player.dll")), "Expected a prepared test installation with no audio adapter.");
      }
      else
      {
         Assert.Equal(record.GetProperty("adapterHash").GetString(), Digest("unda22_player.dll"));
      }
      var installation = new UpdateInstallation(Field("id"), Field("channel"), Field("version"), release.GetProperty("Version").GetString(),
         false, exe, Path.Combine(root, "Update.exe"), Path.Combine(root, "packages"));
      Assert.NotNull(InstalledUpdates.Open(installation, new FileActivityLog(profile.FullName, "discovery")));

      ///////////////////////////////////////////////////////////
      // Compare files by content independently of timestamps. //
      ///////////////////////////////////////////////////////////
      string Digest(string name)
      {
         using FileStream stream = File.OpenRead(Path.Combine(current, name));
         return Convert.ToHexString(SHA256.HashData(stream));
      }
   }



   /// <summary>Leave support and Quit available and preserve the listener's preferences through a failed startup.</summary>
   private void InspectRecovery(string exe, string version, string title, DirectoryInfo profile)
   {
      string file = Path.Combine(profile.FullName, "settings.json");
      File.WriteAllText(file, """{"Volume":26,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false}""");
      RunIsolatedPlayer(IsolatedLaunch(exe, profile), version, title, window =>
      {
         CheckAudioRecovery(window);
         WaitForActivity(profile, "Updates · Automatic checks disabled.");
         using var automation = new UIA3Automation();
         using var app = Application.Attach(window.Properties.ProcessId.Value);
         Button settings = Find(window, "Settings").AsButton();
         settings.Focus();
         Assert.True(Retry.WhileFalse(() => settings.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(2)).Success);
         settings.Invoke();
         foreach(string id in new[] { "ActivityLog", "Support", "Issues", "ReportIssue" })
         {
            Assert.True(FindInPlayer(app, automation, id).IsEnabled);
         }
         settings.Invoke();
      });
      CheckPreferences(file);
      string[] entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(log => File.ReadLines(log.FullName)).ToArray();
      Assert.NotEmpty(entries);
      Assert.False(entries.Any(line => line.Contains("Transport · Starting", StringComparison.Ordinal) ||
         line.Contains("Updates · Evaluating startup check.", StringComparison.Ordinal)), "Playback or a startup check began during recovery.");
      output.WriteLine($"Signed {version} · Reinstall guidance, help commands, quiet exit and saved preferences verified.");
   }



   /// <summary>Read the live splash before skipping it. Inspect support actions without opening any links.</summary>
   private void CheckFirstLaunch(Window window, string channel, string label, DirectoryInfo profile)
   {
      SkipVerifiedSplash(window, label, profile);
      using var automation = new UIA3Automation();
      using var app = Application.Attach(window.Properties.ProcessId.Value);
      Slider volume = Find(window, "Volume").AsSlider();
      Assert.Equal(17, volume.Value);
      volume.Value = 26;
      WaitForActivity(profile, "Updates · Installed application verified.");
      OpenAboutFromSettings(window, app, automation);
      VerifyAbout(window, channel, label, profile);
      ChooseUpdatePreference(window, app, automation, "Turn on");
      WaitForActivity(profile, "Updates · Startup checks enabled.");
      ChooseUpdatePreference(window, app, automation, "Turn off");
      WaitForActivity(profile, "Updates · Startup checks disabled.");
      OpenSettings(window);
      FindInPlayer(app, automation, "ShowSplash").Patterns.Toggle.Pattern.Toggle();
      WaitForActivity(profile, "Settings · Show splash at startup off.");
   }



   /// <summary>Require foreground ownership before opening a light-dismiss menu.</summary>
   private static void OpenSettings(Window window)
   {
      // A topmost test window can expose keyboard focus on a button while another app owns the foreground.
      nint handle = window.Properties.NativeWindowHandle.Value;
      Button settings = Find(window, "Settings").AsButton();
      window.Focus();
      settings.Focus();
      Assert.True(Retry.WhileFalse(() => WindowsLifecycle.GetForegroundWindow() == handle &&
         settings.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(2)).Success,
         "The player and Settings button must have focus before opening the menu.");
      settings.Invoke();
   }



   /// <summary>Inspect one Settings opening across a player refresh without reopening a dismissed flyout.</summary>
   private void OpenAboutFromSettings(Window window, Application app, UIA3Automation automation)
   {
      nint handle = window.Properties.NativeWindowHandle.Value;
      OpenSettings(window);
      MenuItem about = FindInPlayer(app, automation, "About").AsMenuItem();
      AutomationElement menu = about.Parent;
      string[] required = ["ActivityLog", "Support", "Issues", "ReportIssue", "CheckUpdates", "AutomaticUpdates", "About"];
      const int Samples = 6;
      for(int sample = 1; sample <= Samples; ++sample)
      {
         if(sample > 1)
         {
            Thread.Sleep(200);
         }
         Assert.True(WindowsLifecycle.GetForegroundWindow() == handle, $"Player lost foreground at Settings sample {sample}.");
         foreach(string id in required)
         {
            AutomationElement? item = menu.FindFirstDescendant(cf => cf.ByAutomationId(id));
            Assert.True(item is not null, $"Missing {id} at Settings sample {sample}.");
            Assert.True(item.IsEnabled, $"Disabled {id} at Settings sample {sample}.");
         }
      }
      output.WriteLine($"Settings · {required.Length} commands remained enabled across {Samples} samples in one opening.");
      about.Invoke();
   }



   /// <summary>Inspect the startup identity and wait for the first actual shader frame before skipping.</summary>
   internal static void SkipVerifiedSplash(Window window, string label, DirectoryInfo profile, int occurrence = 1)
   {
      CheckLabel(window, label);
      WaitForActivity(profile, "Visuals · Blue Hour eclipse presented in the splash.", occurrence);
      Find(window, "SkipSplash").AsButton().Invoke();
   }



   /// <summary>Check the open About screen against the same release and close it through the visible control.</summary>
   internal static void VerifyAbout(Window window, string channel, string label, DirectoryInfo profile, int occurrence = 1)
   {
      Assert.Equal($"ABOUT UNDA22  ·  {channel.ToUpperInvariant()}", Find(window, "StartupStage").Name);
      CheckLabel(window, label);
      AutomationElement creator = Find(window, "AboutCreator");
      Assert.False(creator.IsOffscreen);
      Assert.Equal("Created by James Maes  ·  KofTwentyTwo", creator.Name);
      WaitForActivity(profile, "Visuals · Blue Hour eclipse presented in About.", occurrence);
      Find(window, "CloseAbout").AsButton().Invoke();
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
   private static void CheckSecondLaunch(Window window, DirectoryInfo profile, int count = 2)
   {
      Assert.Equal(26, Find(window, "Volume").AsSlider().Value);
      Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("SkipSplash")));
      WaitForActivity(profile, "Updates · Automatic checks disabled.", count);
      WaitForActivity(profile, " OUTPUT", count);
   }



   /// <summary>Exercise the real consent dialog. Never check the feed or accept an installation.</summary>
   private static void ChooseUpdatePreference(Window window, Application app, UIA3Automation automation, string choice)
   {
      OpenSettings(window);
      FindInPlayer(app, automation, "AutomaticUpdates").AsMenuItem().Invoke();
      AutomationElement action = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName(choice)),
         TimeSpan.FromSeconds(4), ignoreException: true).Result ?? throw new InvalidOperationException("Missing update choice " + choice);
      action.AsButton().Invoke();
   }



   /// <summary>Observe only fixed application messages. Do not copy device names into test failures.</summary>
   private static void WaitForActivity(DirectoryInfo profile, string text, int count = 1, int seconds = 4)
   {
      string[] entries = [];
      bool seen = Retry.WhileFalse(() =>
      {
         entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => LogTail.Read(file.FullName).Lines).ToArray();
         return entries.Count(line => line.Contains(text, StringComparison.Ordinal)) >= count;
      }, TimeSpan.FromSeconds(seconds), ignoreException: true).Success;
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
   private static void CheckActivity(DirectoryInfo profile, bool checkFeed)
   {
      string[] entries = profile.EnumerateFiles("*.log", SearchOption.AllDirectories).SelectMany(file => File.ReadLines(file.FullName)).ToArray();
      /////////////////////////////////////////////////////
      // Count occurrences within the captured evidence. //
      /////////////////////////////////////////////////////
      int Count(string text) => entries.Count(line => line.Contains(text, StringComparison.Ordinal));
      Assert.Equal(1, Count("Startup · Showing the Blue Hour splash."));
      Assert.Equal(1, Count("About · Opening the credits."));
      Assert.Equal(2, Count("Startup · Discovering audio outputs and inputs."));
      Assert.Equal(0, Count("SCAN UNAVAILABLE"));
      Assert.Equal(2, entries.Count(line => line.Contains(" OUTPUT", StringComparison.Ordinal) && line.Contains(" INPUT", StringComparison.Ordinal)));
      Assert.Equal(2, Count("Updates · Installed application verified."));
      Assert.Equal(2, Count("Updates · Automatic checks disabled."));
      Assert.Equal(0, Count("Updates · Evaluating startup check."));
      Assert.Equal(checkFeed ? 2 : 0, Count("Updates · Opened manual check."));
      Assert.Equal(checkFeed ? 2 : 0, Count("Updates · Manual check found no newer release."));
      Assert.Equal(0, Count("Updates · Download approved."));
      Assert.Equal(0, Count("Updates · Restart approved"));
      Assert.Equal(0, Count("Transport · Starting"));
   }
}
