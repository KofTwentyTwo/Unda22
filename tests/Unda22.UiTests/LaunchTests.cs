/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Patterns;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using KofTwentyTwo.AppKit;
using Windows.Media.Control;
using Xunit.Abstractions;
using TrayGesture = Unda22.UiTests.WindowsLifecycle.TrayGesture;
using VirtualKey = Windows.System.VirtualKey;
using WindowVisualState = FlaUI.Core.Definitions.WindowVisualState;


namespace Unda22.UiTests;

/// <summary>Run against the actual release output in isolated per-test profiles.</summary>
[Collection("Player desktop")]
public sealed partial class LaunchTests(ITestOutputHelper output)
{
   /// <summary>Check the accessible tree, quiet startup, duplicate activation and clean shutdown.</summary>
   [Fact]
   public async Task OpensOneQuietPlayer()
   {
      await RunPlayer(missing: null, async (start, window) =>
      {
         CheckInitialVisual(window);
         Assert.Contains("96 kHz", Find(window, "Quality").Name, StringComparison.Ordinal);
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Elapsed listening time 0:00:00", Find(window, "Elapsed").Name);
         Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("CheckUpdates")));
         Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("AutomaticUpdates")));
         Button button = Find(window, "Transport").AsButton();
         Assert.Equal("Play", button.Name);
         Assert.True(button.IsEnabled);
         Assert.True(button.Properties.IsKeyboardFocusable.Value);
         Slider volume = Find(window, "Volume").AsSlider();
         Assert.Equal("Volume", volume.Name);
         Assert.True(volume.Properties.IsKeyboardFocusable.Value);
         Assert.Equal(0, volume.Value);
         CheckKeyboard(window, volume, "normal");
         CheckSettings(window);
         bool live = string.Equals(Environment.GetEnvironmentVariable("UNDA22_LIVE_TEST"), "1", StringComparison.Ordinal);
         if(live)
         {
            await LiveVisuals(start, window, button, new PresentationProbe(start.Environment["UNDA22_DATA_DIR"]!, output));
         }
         CheckCompactOutput(window, volume, live);

         CheckKeyboard(window, volume, "compact");
         CheckPhraseCommands(window, holdRequested: live);
         using Process other = Process.Start(start) ?? throw new InvalidOperationException("Second launch failed.");
         Assert.True(other.WaitForExit(10000));
         Assert.Equal(0, other.ExitCode);
         Assert.Equal("Play", button.Name);
         volume.Value = 35;
         Assert.True(Retry.WhileFalse(() => volume.Value == 35, TimeSpan.FromSeconds(2)).Success);
         Button mute = Find(window, "Mute").AsButton();
         Assert.Equal("Mute", mute.Name);
         mute.Invoke();
         Assert.True(Retry.WhileFalse(() => volume.Value == 0 && string.Equals(mute.Name, "Unmute", StringComparison.Ordinal), TimeSpan.FromSeconds(2)).Success);
         mute.Invoke();
         Assert.True(Retry.WhileFalse(() => volume.Value == 35 && string.Equals(mute.Name, "Mute", StringComparison.Ordinal), TimeSpan.FromSeconds(2)).Success);
      });
   }



   /// <summary>Leave a low level muted across Quit, then reach zero with the keyboard and unmute again.</summary>
   [Fact]
   public void UnmutePreservesLevelAcrossQuitAndKeyboardSilence()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      string title = Distribution.Identity(version).DisplayName;
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-mute-");
      try
      {
         File.WriteAllText(Path.Combine(profile.FullName, "settings.json"),
            """{"Volume":7,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         ProcessStartInfo start = IsolatedLaunch(exe, profile);
         RunQuietPlayer(start, version, title, window =>
         {
            Assert.Equal(7, Find(window, "Volume").AsSlider().Value);
            Find(window, "Mute").AsButton().Invoke();
            WaitForVolume(window, 0);
         });
         RunQuietPlayer(start, version, title, window =>
         {
            WaitForVolume(window, 0);
            Button mute = Find(window, "Mute").AsButton();
            mute.Invoke();
            WaitForVolume(window, 7);
            Slider volume = Find(window, "Volume").AsSlider();
            volume.Value = 1;
            WaitForVolume(window, 1);
            volume.Focus();
            Assert.True(Retry.WhileFalse(() => volume.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(2)).Success);
            using var running = Process.GetProcessById(window.Properties.ProcessId.Value);
            new WindowsLifecycle(running).Press(window.Properties.NativeWindowHandle.Value, VirtualKey.Left);
            WaitForVolume(window, 0);
            mute.Invoke();
            WaitForVolume(window, 1);
         });
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Match the audible control, visible readout and accessible action before continuing.</summary>
   private static void WaitForVolume(Window window, int expected)
   {
      Slider slider = Find(window, "Volume").AsSlider();
      AutomationElement label = Find(window, "VolumeReadout");
      AutomationElement mute = Find(window, "Mute");
      string text = FormattableString.Invariant($"{expected}%");
      string action = expected == 0 ? "Unmute" : "Mute";
      Assert.True(Retry.WhileFalse(() => slider.Value == expected && string.Equals(label.Name, text, StringComparison.Ordinal) &&
         string.Equals(mute.Name, action, StringComparison.Ordinal), TimeSpan.FromSeconds(2)).Success,
         $"Expected {text} and {action}, found {slider.Value}% and {mute.Name}.");
   }



   /// <summary>Use the actual WinUI keyboard path in both player layouts without starting playback.</summary>
   [Fact]
   public void ReadsListeningGuideWithKeyboard()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-guide-");
      try
      {
         File.WriteAllText(Path.Combine(profile.FullName, "settings.json"),
            """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         RunQuietPlayer(IsolatedLaunch(exe, profile), version, Distribution.Identity(version).DisplayName, window =>
         {
            Assert.False(Find(window, "Now").IsOffscreen);
            Slider volume = Find(window, "Volume").AsSlider();
            CheckKeyboard(window, volume, "normal");
            ReadGuide(window, "normal");
            CheckCompactOutput(window, volume, live: false);
            Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Now")) is null or { IsOffscreen: true },
               TimeSpan.FromSeconds(3)).Success);
            CheckKeyboard(window, volume, "compact");
            ReadGuide(window, "compact");
         });
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Exercise the actual player’s Escape accelerator and Close button, including the renderer fallback.</summary>
   [Fact]
   public void DismissesAboutAndRestoresFocus()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      string title = Distribution.Identity(version).DisplayName;
      foreach(bool fallback in new[] { false, true })
      {
         DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-about-");
         try
         {
            string player = fallback ? IncompleteCopy(exe, profile, "Unda22.Graphics.dll") : exe;
            string file = Path.Combine(profile.FullName, "settings.json");
            File.WriteAllText(file, """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
            RunQuietPlayer(IsolatedLaunch(player, profile), version, title, window => CheckAboutFocus(window, file, fallback));
            Assert.Equal(2, CountEvents(file, "About · Opening the credits."));
            Assert.Equal(2, CountEvents(file, "About · Closed the credits."));
            Assert.Equal(0, CountEvents(file, "Transport · Starting"));
            output.WriteLine($"About {(fallback ? "fallback" : "eclipse")} - Escape and Close returned focus to Settings");
         }
         finally
         {
            Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
         }
      }
   }



   /// <summary>Reopen from the same button and require a fresh presentation or fallback on each visit.</summary>
   private static void CheckAboutFocus(Window window, string file, bool fallback)
   {
      using var automation = new UIA3Automation();
      using var running = Process.GetProcessById(window.Properties.ProcessId.Value);
      using var app = Application.Attach(running.Id);
      var signals = new WindowsLifecycle(running);
      Button settings = Find(window, "Settings").AsButton();
      string activity = fallback ? "Visuals · Eclipse unavailable. Using the in-window fallback." : "Visuals · Blue Hour eclipse presented in About.";
      for(int visit = 1; visit <= 2; ++visit)
      {
         settings.Focus();
         settings.Invoke();
         FindInPlayer(app, automation, "About").AsMenuItem().Invoke();
         Assert.True(Retry.WhileFalse(() => CountEvents(file, activity) == visit, TimeSpan.FromSeconds(5)).Success, activity);
         Button close = Find(window, "CloseAbout").AsButton();
         Assert.Equal("Created by James Maes  ·  KofTwentyTwo", Find(window, "AboutCreator").Name);
         Assert.False(Find(window, "AboutVersionText").IsOffscreen);
         if(visit == 1)
         {
            close.Focus();
            signals.Press(window.Properties.NativeWindowHandle.Value, Windows.System.VirtualKey.Escape);
         }
         else
         {
            close.Invoke();
         }
         Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("CloseAbout")) is null &&
            !settings.IsOffscreen && settings.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(3)).Success,
            $"About visit {visit} did not restore Settings focus.");
      }
   }



   /// <summary>Address only the active input child of our own test window.</summary>
   private void ReadGuide(Window window, string layout)
   {
      using var automation = new UIA3Automation();
      using var running = Process.GetProcessById(window.Properties.ProcessId.Value);
      using var app = Application.Attach(running.Id);
      var signals = new WindowsLifecycle(running);
      nint handle = window.Properties.NativeWindowHandle.Value;
      Button settings = Find(window, "Settings").AsButton();
      settings.Focus();
      settings.Invoke();
      FindInPlayer(app, automation, "Guide").AsMenuItem().Invoke();
      AutomationElement guide = Find(window, "ListeningGuide");
      Assert.True(Retry.WhileFalse(() => guide.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(3)).Success, "Guide focus");
      Assert.Equal(ListeningNotes.From(default).Detail, Find(window, "GuideNotes").Name);
      IScrollPattern scroll = guide.Patterns.Scroll.Pattern;
      Assert.True(scroll.VerticallyScrollable.Value);
      Assert.False(scroll.HorizontallyScrollable.Value);
      Assert.Equal(0, scroll.VerticalScrollPercent.Value);
      signals.Press(handle, Windows.System.VirtualKey.PageDown);
      Assert.True(Retry.WhileFalse(() => scroll.VerticalScrollPercent.Value > 0, TimeSpan.FromSeconds(2)).Success, "Page Down");
      signals.Press(handle, Windows.System.VirtualKey.Tab);
      Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByName("Done")) is { } done &&
         done.Properties.HasKeyboardFocus.ValueOrDefault && !done.IsOffscreen, TimeSpan.FromSeconds(2)).Success, "Tab to Done");
      signals.Press(handle, Windows.System.VirtualKey.Enter);
      Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ListeningGuide")) is null &&
         settings.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(3)).Success, "Enter to return to Settings");
      output.WriteLine($"Guide {layout} - DJ notes, Page Down, Tab, Enter, Settings");
   }



   /// <summary>At the minimum size, keep the active output line and the volume thumb in reach after a wake.</summary>
   private static void CheckCompactOutput(Window window, Slider volume, bool live)
   {
      int width = window.BoundingRectangle.Width;
      window.Patterns.Transform.Pattern.Resize(320, 300);
      Assert.True(Retry.WhileFalse(() => window.BoundingRectangle.Width < width, TimeSpan.FromSeconds(3)).Success);
      AutomationElement outputLine = Find(window, live ? "OutputAdvice" : "Quality");
      if(live)
      {
         Assert.Equal("Check your audio output. Press Play.", outputLine.Name);
      }
      Assert.True(Retry.WhileFalse(() => volume.BoundingRectangle.Width >= window.BoundingRectangle.Width * 0.23
         && !outputLine.IsOffscreen && outputLine.BoundingRectangle.Bottom < window.BoundingRectangle.Bottom, TimeSpan.FromSeconds(3)).Success);
   }



   /// <summary>Verify help and preferences from the player without following external links.</summary>
   private static void CheckSettings(Window window)
   {
      using var automation = new UIA3Automation();
      using var process = Application.Attach(window.Properties.ProcessId.Value);
      Button settings = Find(window, "Settings").AsButton();
      settings.Invoke();
      foreach(string id in new[] { "SourceRate", "ShowSplash", "Guide", "ActivityLog", "Support", "Issues", "ReportIssue", "About" })
      {
         Assert.True(FindInPlayer(process, automation, id).IsEnabled);
      }
      FindInPlayer(process, automation, "ShowNotes").Patterns.Toggle.Pattern.Toggle();
      Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Now")) is null or { IsOffscreen: true },
         TimeSpan.FromSeconds(3)).Success);
      settings.Invoke();
      FindInPlayer(process, automation, "ShowNotes").Patterns.Toggle.Pattern.Toggle();
      Assert.False(Find(window, "Now").IsOffscreen);
      settings.Invoke();
      FindInPlayer(process, automation, "About").AsMenuItem().Invoke();
      AutomationElement creator = Find(window, "AboutCreator");
      Assert.False(creator.IsOffscreen);
      Assert.Equal("Created by James Maes  ·  KofTwentyTwo", creator.Name);
      foreach((string id, string name) in new[] { ("AboutAuthor", "James Maes"), ("AboutBrand", "KofTwentyTwo") })
      {
         AutomationElement link = Find(window, id);
         Assert.Equal(name, link.Name);
         Assert.True(link.Properties.IsKeyboardFocusable.Value);
         Assert.True(link.Patterns.Invoke.IsSupported);
      }
      AutomationElement build = Find(window, "AboutVersionText");
      Assert.Contains("Version ", build.Name, StringComparison.Ordinal);
      Assert.Contains("Build ", build.Name, StringComparison.Ordinal);
      Assert.True(build.Name.Contains("Published ", StringComparison.Ordinal) || build.Name.Contains("Unpublished", StringComparison.Ordinal));
      if(Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE") is { Length: > 0 })
      {
         (string channel, string label) = LayoutTests.ExpectedIdentity();
         Assert.Equal(label, build.Name.ReplaceLineEndings(" | "));
         Assert.Equal($"ABOUT UNDA22  ·  {channel}", Find(window, "StartupStage").Name);
      }
      Find(window, "CloseAbout").AsButton().Invoke();
      Assert.False(Find(window, "Settings").IsOffscreen);
   }



   /// <summary>Traverse every current action in both window sizes, adjusting only the muted, paused test player.</summary>
   private void CheckKeyboard(Window window, Slider volume, string layout)
   {
      using var running = Process.GetProcessById(window.Properties.ProcessId.Value);
      var signals = new WindowsLifecycle(running);
      nint handle = window.Properties.NativeWindowHandle.Value;
      string[] order = ["Transport", "Mute", "Volume", "Mode", "Stay", "Move", "Visuals", "Settings", "Quit"];
      AutomationElement[] controls = [.. order.Select(id => Find(window, id))];
      controls[0].Focus();
      foreach(AutomationElement control in controls)
      {
         if(!ReferenceEquals(control, controls[0]))
         {
            signals.Press(handle, VirtualKey.Tab);
         }
         bool focused = Retry.WhileFalse(() => control.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(2)).Success;
         string? actual = controls.FirstOrDefault(item => item.Properties.HasKeyboardFocus.ValueOrDefault)?.AutomationId;
         Assert.True(focused, $"Expected {control.AutomationId} in {layout}, focused {actual}.");
         Assert.False(string.IsNullOrWhiteSpace(control.Name));
         Assert.False(control.IsOffscreen);
         if(control.AutomationId is "Volume")
         {
            Assert.Equal("Play", controls[0].Name);
            Assert.Equal(0, volume.Value);
            AutomationElement label = Find(window, "VolumeReadout");
            // The slider's UIA rectangle follows thumb overhang. The WinUI drag test measures the fixed track directly.
            AutomationElement[] anchors = [Find(window, "Performance"), .. controls.Where(item => !ReferenceEquals(item, control))];
            System.Drawing.Rectangle[] original = [.. anchors.Select(item => item.BoundingRectangle)];
            Adjust(1);
            Adjust(0);
            Adjust(25);
            Adjust(74);
            Adjust(100);
            Adjust(0);
            Assert.Equal("Unmute", controls[1].Name);
            output.WriteLine($"Keyboard volume {layout} - 0%, 25%, 74%, 100%, muted");

            /////////////////////////////////////////////////////////////
            // Change a control through the supported automation path. //
            /////////////////////////////////////////////////////////////
            void Adjust(int expected)
            {
               int change = expected - (int)volume.Value;
               VirtualKey key = change > 0 ? VirtualKey.Right : VirtualKey.Left;
               for(int i = 0; i < Math.Abs(change); ++i)
               {
                  signals.Press(handle, key);
               }
               string text = FormattableString.Invariant($"{expected}%");
               Assert.True(Retry.WhileFalse(() => volume.Value == expected && string.Equals(label.Name, text, StringComparison.Ordinal),
                  TimeSpan.FromSeconds(2)).Success, $"{layout} after {key} expected {text}, found {volume.Value} and {label.Name}.");
               Assert.True(volume.Properties.HasKeyboardFocus.ValueOrDefault);
               Assert.Equal(original, anchors.Select(item => item.BoundingRectangle));
            }
         }
      }
      controls[0].Focus();
      output.WriteLine($"Keyboard {layout} - {string.Join(' ', order)}");
   }



   /// <summary>Confirm mute, start a real endpoint and exercise the chosen display before changing gain.</summary>
   private async Task LiveVisuals(ProcessStartInfo start, Window window, Button play, PresentationProbe probe)
   {
      Assert.Equal("Unmute", Find(window, "Mute").Name);
      play.Invoke();
      Assert.True(Retry.WhileFalse(() => string.Equals(Find(window, "Status").Name, "Playing", StringComparison.Ordinal), TimeSpan.FromSeconds(6)).Success, "No live endpoint");
      GlobalSystemMediaTransportControlsSessionManager sessions = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
      string source = await MediaKeys(sessions, play);
      Button visuals = Find(window, "Visuals").AsButton();
      using var automation = new UIA3Automation();
      using var process = Application.Attach(window.Properties.ProcessId.Value);
      Window surface = OpenDisplay(process, automation, visuals);
      using var running = Process.GetProcessById(window.Properties.ProcessId.Value);
      var signals = new WindowsLifecycle(running);
      CheckIdleControls(surface, signals);
      await probe.HideAndRestore(surface.Properties.NativeWindowHandle.Value);
      await probe.CoverAndRestore(window, surface);
      Choose(process, automation, visuals, "Off");
      ExpectVisual(visuals, null);
      await probe.VerifyAudioOnly();
      output.WriteLine("Visuals off - player dismissed the scene during playback");
      Assert.True(ListeningTime(window) > TimeSpan.Zero);
      await CheckEmbeddedScenes(window, process, automation, visuals, probe);
      await Reopen(running, start, window, probe);

      await CheckSceneExits(window, process, automation, signals, probe);
      await PowerRecovery(window, play, signals, probe, () => OpenDisplay(process, automation, visuals));
      Assert.Equal("Pause", play.Name);
      Assert.Equal(source, await MediaKeys(sessions, play));
      AutomationElement status = Find(window, "Status");
      Assert.True(Retry.WhileFalse(() => status.Name is "Playing", TimeSpan.FromSeconds(6)).Success);
      using var announcements = new LiveRegionProbe(window);
      play.Invoke();
      Assert.True(Retry.WhileFalse(() => status.Name is "Paused", TimeSpan.FromSeconds(3)).Success);
      announcements.Expect(status);
      signals.AutomaticWake(window.Properties.NativeWindowHandle.Value);
      Assert.True(Retry.WhileFalse(() => status.Name.Contains("Check your audio output", StringComparison.Ordinal), TimeSpan.FromSeconds(3)).Success);
      Assert.True(Retry.WhileFalse(() => sessions.GetSessions().All(session => !string.Equals(session.SourceAppUserModelId, source, StringComparison.Ordinal)),
         TimeSpan.FromSeconds(4)).Success, "Windows still offers media keys after waking from pause.");
      Assert.Equal("Play", play.Name);
      announcements.Expect(status);
      output.WriteLine("Live region - pause and output check");
      output.WriteLine("Media keys - restored after Play, released after waking from pause");
   }



   /// <summary>Check the initial scene before applying a choice.</summary>
   private static void CheckInitialVisual(Window window)
   {
      Assert.Equal("Blue Hour", Find(window, "Performance").Name);
      Assert.Equal("FLOW", Find(window, "Mode").Name);
      Button visual = Find(window, "Visuals").AsButton();
      ExpectVisual(visual, "Blue Hour · In player");
      using var automation = new UIA3Automation();
      using var process = Application.Attach(window.Properties.ProcessId.Value);
      Choose(process, automation, visual, "Off");
      ExpectVisual(visual, null);
   }



   /// <summary>Each in-player choice must animate without losing audio or opening a full-screen view.</summary>
   private static async Task CheckEmbeddedScenes(Window window, Application process, UIA3Automation automation,
      Button visuals, PresentationProbe probe)
   {
      Assert.Contains("continuous", Find(window, "Performance").Properties.HelpText.ValueOrDefault, StringComparison.Ordinal);
      Assert.Contains("Windows", Find(window, "Quality").Properties.HelpText.ValueOrDefault, StringComparison.Ordinal);
      System.Drawing.Rectangle original = window.BoundingRectangle;
      foreach((string id, string label) in new[] { ("BlueHour", "Blue Hour"), ("Spectrum", "Hi-Fi Spectrum"), ("StereoVu", "Stereo VU") })
      {
         Choose(process, automation, visuals, id);
         ExpectVisual(visuals, label + " · In player");
         Assert.Equal(original, window.BoundingRectangle);
         await probe.VerifyReopenedDisplay();
         Assert.Equal("Pause", Find(window, "Transport").Name);
         Assert.DoesNotContain(process.GetAllTopLevelWindows(automation),
            candidate => candidate.FindFirstDescendant(cf => cf.ByAutomationId("ExitVisuals")) is not null);
         Choose(process, automation, visuals, "Off");
         ExpectVisual(visuals, null);
         await probe.VerifyAudioOnly();
      }
   }



   /// <summary>Select one scene through the visible picker.</summary>
   private static void Choose(Application process, UIA3Automation automation, Button button, string id, bool fullScreen = false)
   {
      button.Invoke();
      if(fullScreen)
      {
         ComboBox destination = FindInPlayer(process, automation, "VisualDestination").AsComboBox();
         destination.Expand();
         destination.Select(1);
      }
      FindInPlayer(process, automation, "Visual" + id).Patterns.Invoke.Pattern.Invoke();
      // The selected label updates before WinUI finishes dismissing the chooser.
      Assert.True(Retry.WhileFalse(() => process.GetAllTopLevelWindows(automation)
         .All(window => window.FindFirstDescendant(cf => cf.ByAutomationId("Visual" + id)) is null),
         TimeSpan.FromSeconds(3), ignoreException: true).Success, $"Visual chooser stayed open after selecting {id}.");
   }



   /// <summary>Wait for the requested scene to become active.</summary>
   private static void ExpectVisual(Button button, string? status)
   {
      Assert.True(Retry.WhileFalse(() => button.Name is "Visuals" &&
         string.Equals(button.Properties.ItemStatus.ValueOrDefault ?? string.Empty, status ?? string.Empty, StringComparison.Ordinal),
         TimeSpan.FromSeconds(4)).Success, "Unexpected visual selection " + button.Properties.ItemStatus.ValueOrDefault);
   }



   /// <summary>Display changes, the overlay button and idle Escape must leave the main player intact.</summary>
   private async Task CheckSceneExits(Window window, Application process, UIA3Automation automation, WindowsLifecycle signals, PresentationProbe probe)
   {
      Button visuals = Find(window, "Visuals").AsButton();
      System.Drawing.Rectangle bounds = window.BoundingRectangle;
      Window restored = OpenDisplay(process, automation, visuals);
      await probe.VerifyReopenedDisplay();
      signals.DisplayChanged(restored.BoundingRectangle.Width, restored.BoundingRectangle.Height);
      ExpectVisual(visuals, null);
      await probe.VerifyAudioOnly();
      Assert.Equal(bounds, window.BoundingRectangle);

      Window overlay = OpenDisplay(process, automation, visuals);
      await probe.VerifyReopenedDisplay();
      WaitForIdle(overlay);
      signals.Press(overlay.Properties.NativeWindowHandle.Value, Windows.System.VirtualKey.F1);
      Button switcher = Find(overlay, "FullScreenVisuals").AsButton();
      Choose(process, automation, switcher, "Spectrum");
      ExpectVisual(visuals, "Hi-Fi Spectrum · Full screen");
      Choose(process, automation, switcher, "StereoVu");
      ExpectVisual(visuals, "Stereo VU · Full screen");
      Find(overlay, "ExitVisuals").Patterns.Invoke.Pattern.Invoke();
      ExpectVisual(visuals, null);
      await probe.VerifyAudioOnly();
      Assert.Equal(bounds, window.BoundingRectangle);
      output.WriteLine("Exit full screen - scene button returned to audio");

      Window reopened = OpenDisplay(process, automation, visuals);
      await probe.VerifyReopenedDisplay();
      WaitForIdle(reopened);
      signals.Press(reopened.Properties.NativeWindowHandle.Value, Windows.System.VirtualKey.Escape);
      ExpectVisual(visuals, null);
      await probe.VerifyAudioOnly();
      Assert.Equal(bounds, window.BoundingRectangle);
      output.WriteLine("Escape - returned to audio from idle with original player bounds");
   }



   /// <summary>The first key reveals a focusable control without activating it. Pointer movement also restores it.</summary>
   private void CheckIdleControls(Window surface, WindowsLifecycle signals)
   {
      nint handle = surface.Properties.NativeWindowHandle.Value;
      WaitForIdle(surface);
      signals.Press(handle, Windows.System.VirtualKey.Enter);
      AutomationElement exit = Find(surface, "ExitVisuals");
      Assert.True(Retry.WhileFalse(() => exit.Properties.HasKeyboardFocus.ValueOrDefault && !exit.IsOffscreen,
         TimeSpan.FromSeconds(2)).Success, "The first key did not reveal and focus Exit.");
      WaitForIdle(surface);
      output.WriteLine("Idle controls - hidden, keyboard focus, hidden");
      if(Environment.GetEnvironmentVariable("UNDA22_POINTER_TEST") is "1")
      {
         signals.PointerMotion(handle, surface.BoundingRectangle,
            () => surface.FindFirstDescendant(cf => cf.ByAutomationId("ExitVisuals")) is { IsOffscreen: false });
         output.WriteLine("Pointer - revealed Exit on the test display");
      }
   }



   /// <summary>After idle there must be no actionable target where the exit button used to be.</summary>
   private static void WaitForIdle(Window surface)
   {
      bool retired = Retry.WhileFalse(() =>
      {
         AutomationElement? exit = surface.FindFirstDescendant(cf => cf.ByAutomationId("ExitVisuals"));
         return exit is null || exit.IsOffscreen;
      }, TimeSpan.FromSeconds(7)).Success;
      Assert.True(retired, "The hidden exit is still exposed as a visible target.");
   }



   /// <summary>Open a fresh surface each time and require a shader frame before issuing system events.</summary>
   private static Window OpenDisplay(Application process, UIA3Automation automation, Button visuals)
   {
      Choose(process, automation, visuals, "BlueHour", fullScreen: true);
      AutomationElement exit = FindInPlayer(process, automation, "ExitVisuals");
      Assert.Equal("Esc", exit.Properties.AcceleratorKey.ValueOrDefault);
      ExpectVisual(visuals, "Blue Hour · Full screen");
      Assert.True(Retry.WhileFalse(() => exit.Properties.HelpText.ValueOrDefault is "Rendering Blue Hour",
         TimeSpan.FromSeconds(12)).Success, "No shader frame reached the composition surface");
      return process.GetAllTopLevelWindows(automation).Single(candidate => candidate.FindFirstDescendant(cf => cf.ByAutomationId("ExitVisuals")) is not null);
   }



   /// <summary>Require a private-route interruption, a silent wake and an intentional restart with the request preserved.</summary>
   private async Task PowerRecovery(Window window, Button play, WindowsLifecycle signals, PresentationProbe probe, Action openScene)
   {
      Button stay = Find(window, "Stay").AsButton();
      Assert.Equal("Stay here", stay.Name);
      stay.Invoke();
      Assert.True(Retry.WhileFalse(() => stay.Name is "Cancel hold" or "Release", TimeSpan.FromSeconds(3)).Success);
      AutomationElement status = Find(window, "Status");
      long previous = 0;
      foreach(bool missedSuspend in new[] { false, true })
      {
         openScene();
         long position = await probe.VerifyReopenedDisplay();
         Assert.True(position >= previous, "Opening visuals reset the performance.");
         string cause = missedSuspend ? "automatic wake" : "suspend";
         using var announcements = new LiveRegionProbe(window);
         if(missedSuspend)
         {
            signals.AutomaticWake(window.Properties.NativeWindowHandle.Value);
         }
         else
         {
            signals.PowerChanged(suspend: true);
         }
         Assert.True(Retry.WhileFalse(() => play.Name is "Play" && status.Name.Contains("Check your audio output", StringComparison.Ordinal)
            && Find(window, "Visuals").Name is "Visuals", TimeSpan.FromSeconds(4)).Success, "Playback remained active after " + cause);
         signals.AutomaticWake(window.Properties.NativeWindowHandle.Value);
         signals.PowerChanged(suspend: false);
         long frozen = await probe.VerifySuspended(position);
         announcements.Expect(status);
         Assert.Equal("Play", play.Name);
         Assert.Equal("Unmute", Find(window, "Mute").Name);
         Assert.True(stay.Name is "Cancel hold" or "Release");
         play.Invoke();
         Assert.True(Retry.WhileFalse(() => status.Name is "Playing", TimeSpan.FromSeconds(6)).Success);
         // A later user-present notification from the same wake must not cancel the listener's Play.
         signals.PowerChanged(suspend: false);
         previous = await probe.VerifyRecovery(cause, frozen);
         announcements.Expect(status);
         output.WriteLine($"Live region - output check and Play after {cause}");
      }
   }



   /// <summary>Target only this isolated player's Windows media session. Never send a global key.</summary>
   private static async Task<string> MediaKeys(GlobalSystemMediaTransportControlsSessionManager manager, Button transport)
   {
      GlobalSystemMediaTransportControlsSession? target = null;
      for(int attempt = 0; attempt < 30 && target is null; ++attempt)
      {
         foreach(GlobalSystemMediaTransportControlsSession session in manager.GetSessions())
         {
            if(!session.SourceAppUserModelId.Contains("Unda22", StringComparison.OrdinalIgnoreCase))
            {
               continue;
            }
            GlobalSystemMediaTransportControlsSessionMediaProperties music = await session.TryGetMediaPropertiesAsync();
            if(string.Equals(music.Artist, "Unda22", StringComparison.Ordinal) && string.Equals(music.Title, "Blue Hour", StringComparison.Ordinal))
            {
               target = session;
               break;
            }
         }
         if(target is null)
         {
            await Task.Delay(100);
         }
      }
      Assert.NotNull(target);
      Assert.True(await target.TryPauseAsync());
      Assert.True(Retry.WhileFalse(() => string.Equals(transport.Name, "Play", StringComparison.Ordinal), TimeSpan.FromSeconds(3)).Success);
      Assert.True(await target.TryPlayAsync());
      Assert.True(Retry.WhileFalse(() => string.Equals(transport.Name, "Pause", StringComparison.Ordinal), TimeSpan.FromSeconds(3)).Success);
      return target.SourceAppUserModelId;
   }



   /// <summary>Look only inside windows owned by this test process, including the flyout.</summary>
   internal static AutomationElement FindInPlayer(Application app, UIA3Automation automation, string id) =>
      Retry.WhileNull(() => app.GetAllTopLevelWindows(automation)
         .Select(window => window.FindFirstDescendant(cf => cf.ByAutomationId(id)))
         .FirstOrDefault(element => element is not null), TimeSpan.FromSeconds(6), ignoreException: true).Result
      ?? throw new InvalidOperationException("Missing display control " + id);



   /// <summary>Queue one move from a new or recovered hold and check that repeats are coalesced.</summary>
   private static void CheckPhraseCommands(Window window, bool holdRequested)
   {
      Button stay = Find(window, "Stay").AsButton();
      Button move = Find(window, "Move").AsButton();
      if(!holdRequested)
      {
         Assert.Equal("Stay here", stay.Name);
         stay.Invoke();
      }
      Assert.True(Retry.WhileFalse(() => stay.Name is "Cancel hold" or "Release", TimeSpan.FromSeconds(2)).Success);
      move.Invoke();
      Assert.True(Retry.WhileFalse(() => !move.IsEnabled && !stay.IsEnabled, TimeSpan.FromSeconds(2)).Success);
      Assert.Equal("Move queued", move.Name);
      Assert.Equal("Play", Find(window, "Transport").Name);
   }



   /// <summary>Check all launch overrides before opening any Windows application.</summary>
   [Theory]
   [Trait("Category", "Prompt")]
   [InlineData("1.0.0+branch-nightly.42", "Unda22", "UNDA22_DATA_DIR")]
   [InlineData("1.0.0-alpha.6+abcdef", "Unda22 Dev", "UNDA22_DEV_DATA_DIR")]
   [InlineData("1.0.0-nightly.20261218+abcdef", "Unda22 Nightly", "UNDA22_NIGHTLY_DATA_DIR")]
   public void RoutesPortableProfile(string version, string name, string active)
   {
      var profile = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "listener"));
      var other = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "other"));
      ProcessStartInfo start = PortableLaunch(AppContext.BaseDirectory, version, profile, other);
      Assert.Equal(Path.Combine(AppContext.BaseDirectory, name + ".exe"), start.FileName);
      foreach(string variable in new[] { "UNDA22_DATA_DIR", "UNDA22_DEV_DATA_DIR", "UNDA22_NIGHTLY_DATA_DIR" })
      {
         Assert.Equal(string.Equals(variable, active, StringComparison.Ordinal) ? profile.FullName : other.FullName, start.Environment[variable]);
      }
   }



   /// <summary>Send every inactive profile to the empty directory checked after Quit.</summary>
   private static ProcessStartInfo PortableLaunch(string root, string version, DirectoryInfo profile, DirectoryInfo other)
   {
      AppInfo product = Distribution.Identity(version);
      ProcessStartInfo start = IsolatedLaunch(Path.Combine(root, product.DisplayName + ".exe"), other);
      start.Environment[product.DataDirectoryVariable] = profile.FullName;
      return start;
   }



   /// <summary>Open the branded launcher that listeners find at the root of the extracted ZIP.</summary>
   [Fact]
   [Trait("Category", "Portable")]
   public void StartsThroughPortableLauncher()
   {
      string supplied = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing portable player.");
      // Windows reports a fully qualified path even when the caller supplied mixed separators.
      string exe = Path.GetFullPath(supplied);
      DirectoryInfo current = new FileInfo(exe).Directory ?? throw new InvalidOperationException("No current folder.");
      string root = current.Parent?.FullName ?? throw new InvalidOperationException("Missing portable root.");
      Assert.Equal("current", current.Name);
      Assert.True(File.Exists(Path.Combine(root, ".portable")));
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing player version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-launcher-");
      try
      {
         DirectoryInfo wrong = profile.CreateSubdirectory("other-channel");
         File.WriteAllText(Path.Combine(profile.FullName, "settings.json"), """{"Volume":17}""");
         ProcessStartInfo start = PortableLaunch(root, version, profile, wrong);
         Assert.True(File.Exists(start.FileName), $"Missing portable launcher {Path.GetFileName(start.FileName)}.");
         RequireIdleChannel(version);
         using Process stub = Process.Start(start) ?? throw new InvalidOperationException("Launcher failed.");
         try
         {
            VerifyPortablePlayer(exe, Path.GetFileNameWithoutExtension(start.FileName));
            Assert.True(stub.WaitForExit(8000));
            Assert.Equal(0, stub.ExitCode);
            Assert.Empty(wrong.EnumerateFileSystemInfos());
            using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(profile.FullName, "settings.json")));
            Assert.Equal(26, settings.RootElement.GetProperty("Volume").GetDouble());
         }
         finally
         {
            if(!stub.HasExited)
            {
               stub.Kill();
               stub.WaitForExit(5000);
            }
         }
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Another channel has its own activation event. Never signal or attach to an existing listener.</summary>
   internal static void RequireIdleChannel(string version)
   {
      string target = Distribution.Identity(version).Id;
      foreach(Process candidate in Process.GetProcessesByName("Unda22"))
      {
         using(candidate)
         {
            try
            {
               string running = candidate.MainModule?.FileVersionInfo.ProductVersion
                  ?? throw new InvalidOperationException("Cannot identify the running player.");
               Assert.NotEqual(target, Distribution.Identity(running).Id, StringComparer.Ordinal);
            }
            catch(InvalidOperationException) when(candidate.HasExited)
            {
               // An exiting player no longer owns its activation event.
            }
         }
      }
   }



   /// <summary>Attach only to the process running the exact executable in this test extraction.</summary>
   private static void VerifyPortablePlayer(string exe, string title)
   {
      using Process player = Retry.WhileNull(() => FindExtractedPlayer(exe), TimeSpan.FromSeconds(15)).Result
         ?? throw new InvalidOperationException("The root launcher did not open the extracted player.");
      try
      {
         // Own the process handle while it is live so the exit code remains observable after Quit.
         Assert.False(player.SafeHandle.IsInvalid);
         using var automation = new UIA3Automation();
         using var app = Application.Attach(player.Id);
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(15)) ?? throw new InvalidOperationException("No portable window.");
         Assert.Equal(title, window.Title);
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Elapsed listening time 0:00:00", Find(window, "Elapsed").Name);
         Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("CheckUpdates")));
         Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("AutomaticUpdates")));
         Assert.Equal("Play", Find(window, "Transport").Name);
         Slider volume = Find(window, "Volume").AsSlider();
         Assert.Equal(17, volume.Value);
         volume.Value = 26;
         Assert.True(Retry.WhileFalse(() => volume.Value == 26, TimeSpan.FromSeconds(2)).Success);
         Find(window, "Quit").AsButton().Invoke();
         Assert.True(player.WaitForExit(8000));
         Assert.Equal(0, player.ExitCode);
      }
      finally
      {
         if(!player.HasExited)
         {
            player.Kill();
            player.WaitForExit(5000);
         }
      }
   }



   /// <summary>Never operate on another installation or a player from a different directory.</summary>
   private static Process? FindExtractedPlayer(string exe)
   {
      foreach(Process candidate in Process.GetProcessesByName("Unda22"))
      {
         try
         {
            if(string.Equals(candidate.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
            {
               return candidate;
            }
         }
         catch(InvalidOperationException)
         {
            // A short-lived launcher can exit between enumeration and inspection.
         }
         candidate.Dispose();
      }
      return null;
   }



   /// <summary>Never alter the installed binaries. Remove the DLL from a private test copy.</summary>
   [Fact]
   public async Task IncompleteInstallGivesRecoveryAdvice()
   {
      await RunPlayer("unda22_player.dll", (_, window) =>
      {
         CheckAudioRecovery(window);
         return Task.CompletedTask;
      });
   }



   /// <summary>The same recovery message and usable actions must survive a missing installed or portable adapter.</summary>
   internal static void CheckAudioRecovery(Window window)
   {
      AutomationElement status = Find(window, "Status");
      Assert.False(status.IsOffscreen);
      Assert.Contains("Reinstall Unda22", status.Name, StringComparison.Ordinal);
      Assert.Equal("Audio engine unavailable", Find(window, "Quality").Name);
      foreach(string id in new[] { "Transport", "Mute", "Volume", "Stay", "Move", "Visuals" })
      {
         Assert.False(Find(window, id).IsEnabled, id);
      }
      Assert.True(Find(window, "Settings").IsEnabled);
      Assert.True(Find(window, "Quit").IsEnabled);
   }



   /// <summary>Force a real optional assembly load failure without changing any installed driver or player.</summary>
   [Theory]
   [InlineData("Unda22.Graphics.dll")]
   [InlineData("Vortice.Direct3D11.dll")]
   public async Task MissingGraphicsKeepsPlayerUsable(string missing)
   {
      await RunPlayer(missing, async (start, window) =>
      {
         Assert.False(File.Exists(Path.Combine(start.WorkingDirectory, missing)));
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Unmute", Find(window, "Mute").Name);
         Button play = Find(window, "Transport").AsButton();
         using var automation = new UIA3Automation();
         using var process = Application.Attach(window.Properties.ProcessId.Value);
         using var player = Process.GetProcessById(window.Properties.ProcessId.Value);
         var windows = new WindowsLifecycle(player);
         nint handle = window.Properties.NativeWindowHandle.Value;
         windows.RequireOnlyPlayerWindow(handle);
         ////////////////////////////////////////////////////////////
         // Exercise the available scenes during the same session. //
         ////////////////////////////////////////////////////////////
         void TryVisuals()
         {
            using var announcements = new LiveRegionProbe(window);
            Button visuals = Find(window, "Visuals").AsButton();
            Choose(process, automation, visuals, "BlueHour", fullScreen: true);
            AutomationElement notice = Find(window, "SceneNotice");
            Assert.True(Retry.WhileFalse(() => !notice.IsOffscreen && notice.Name.Contains("Visuals unavailable", StringComparison.Ordinal),
               TimeSpan.FromSeconds(5)).Success, "No visible explanation for the missing renderer.");
            announcements.Expect(notice);
            output.WriteLine("Live region - visuals unavailable");
            Assert.Equal("Visuals", visuals.Name);
            Assert.Equal(notice.Name, visuals.Properties.HelpText.ValueOrDefault);
            Assert.DoesNotContain(process.GetAllTopLevelWindows(automation), candidate => candidate.Title is "Blue Hour · Unda22");
            windows.RequireOnlyPlayerWindow(handle);
            Choose(process, automation, visuals, "Off");
            ExpectVisual(visuals, null);
            Assert.True(Retry.WhileFalse(() => visuals.Properties.HelpText.ValueOrDefault?.Contains("Stereo VU", StringComparison.Ordinal) == true &&
               window.FindFirstDescendant(cf => cf.ByAutomationId("SceneNotice")) is null or { IsOffscreen: true },
               TimeSpan.FromSeconds(4)).Success, "Off left stale graphics recovery advice.");
         }

         if(string.Equals(Environment.GetEnvironmentVariable("UNDA22_LIVE_TEST"), "1", StringComparison.Ordinal))
         {
            play.Invoke();
            Assert.True(Retry.WhileFalse(() => Find(window, "Status").Name is "Playing", TimeSpan.FromSeconds(6)).Success);
            var probe = new PresentationProbe(start.Environment["UNDA22_DATA_DIR"]!, output);
            await probe.VerifyGraphicsFailure(TryVisuals);
            Assert.Equal("Playing", Find(window, "Status").Name);
            play.Invoke();
            Assert.True(Retry.WhileFalse(() => play.Name is "Play", TimeSpan.FromSeconds(3)).Success);
         }
         else
         {
            TryVisuals();
            Assert.Equal("Ready", Find(window, "Status").Name);
         }
         Assert.True(play.IsEnabled);
         output.WriteLine($"Graphics recovery - {missing}");
      });
   }



   /// <summary>Wait for a real UI Automation element without moving the pointer or sending global input.</summary>
   internal static AutomationElement Find(Window window, string id) =>
      Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId(id)), TimeSpan.FromSeconds(5)).Result
      ?? throw new InvalidOperationException("Missing control " + id);



   /// <summary>Keep test data and the real profile separate. Close only the process this test started.</summary>
   private async Task RunPlayer(string? missing, Func<ProcessStartInfo, Window, Task> verify)
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Set K22_UITEST_EXE to the Release player.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-ui-");
      try
      {
         exe = missing is null ? exe : IncompleteCopy(exe, profile, missing);
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, missing is null ? """{"Volume":0}""" : """{"Volume":0,"CheckForUpdatesOnStartup":false}""");
         ProcessStartInfo start = IsolatedLaunch(exe, profile);
         await VerifyPlayerAsync(start, file, missing, verify);
      }
      catch
      {
         foreach(string log in Directory.EnumerateFiles(profile.FullName, "unda22-*.log", SearchOption.AllDirectories))
         {
            string target = Path.Combine(Path.GetTempPath(), profile.Name + ".log");
            File.Copy(log, target, overwrite: true);
         }
         throw;
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Guard the target channel before launch and attach only to the new process.</summary>
   private async Task VerifyPlayerAsync(ProcessStartInfo start, string file, string? missing, Func<ProcessStartInfo, Window, Task> verify)
   {
      using var automation = new UIA3Automation();
      string version = FileVersionInfo.GetVersionInfo(start.FileName).ProductVersion ?? throw new InvalidOperationException("Missing player version.");
      // Recovery tests target one window. The full lifecycle test drives system media keys.
      if(missing is null)
      {
         Assert.Empty(Process.GetProcessesByName("Unda22"));
      }
      else
      {
         RequireIdleChannel(version);
      }
      using Process process = Process.Start(start) ?? throw new InvalidOperationException("The player failed to start.");
      using var app = Application.Attach(process.Id);
      try
      {
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(20)) ?? throw new InvalidOperationException("Player did not open.");
         Assert.Equal(Distribution.Identity(version).DisplayName, window.Title);
         WindowsLifecycle? lifecycle = missing is not null ? null : ObservePlayer(process, start.FileName);
         lifecycle?.WaitForIcon(present: true);
         await verify(start, window);
         System.Drawing.Rectangle expected = window.BoundingRectangle;
         if(lifecycle is not null)
         {
            await CheckLockedSaveAsync(file, () => Reopen(process, start, window, null));
            CheckTrayActivation(process, window, lifecycle, file, "Move queued", requireForeground: true);
            Assert.Equal("Move queued", Find(window, "Move").Name);
         }
         if(missing is "unda22_player.dll")
         {
            window.Close();
         }
         else
         {
            Find(window, "Quit").AsButton().Invoke();
         }
         Assert.True(process.WaitForExit(8000));
         Assert.Equal(0, process.ExitCode);
         await CheckExitAsync(lifecycle, file, start, expected);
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



   /// <summary>Keep the previous settings intact and count warnings without exporting device names.</summary>
   private static async Task CheckLockedSaveAsync(string file, Func<Task> close)
   {
      const string Warning = "[WARN] Settings · Could not save preferences.";
      using FileStream locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
      byte[] previous = File.ReadAllBytes(file);
      int before = CountEvents(file, Warning);
      await close();
      Assert.Equal(previous, File.ReadAllBytes(file));
      Assert.Equal(before + 1, CountEvents(file, Warning));
   }



   /// <summary>Count only the requested event in the isolated profile. Keep all device data private.</summary>
   private static int CountEvents(string settings, string message)
   {
      int count = 0;
      foreach(string path in Directory.EnumerateFiles(Path.GetDirectoryName(settings)!, "unda22-*.log", SearchOption.AllDirectories))
      {
         using var log = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
         while(log.ReadLine() is { } line)
         {
            if(line.Contains(message, StringComparison.Ordinal))
            {
               count++;
            }
         }
      }
      return count;
   }



   /// <summary>Start a fresh session with the same profile. A tray reactivation alone cannot exercise saved placement.</summary>
   private async Task CheckRestartAsync(ProcessStartInfo start, System.Drawing.Rectangle expected, JsonElement saved, string file)
   {
      using var automation = new UIA3Automation();
      using Process process = Process.Start(start) ?? throw new InvalidOperationException("Player restart failed.");
      using var app = Application.Attach(process.Id);
      try
      {
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(20)) ?? throw new InvalidOperationException("No second window.");
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Play", Find(window, "Transport").Name);
         Assert.Equal(35, Find(window, "Volume").AsSlider().Value);
         Assert.Equal("Move on", Find(window, "Move").Name);
         Assert.Equal(expected, window.BoundingRectangle);
         uint dpi = WindowsLifecycle.GetDpiForWindow(window.Properties.NativeWindowHandle.Value);
         Assert.NotEqual(0u, dpi);
         int width = saved.GetProperty("Width").GetInt32();
         int height = saved.GetProperty("Height").GetInt32();
         output.WriteLine($"Compact save - {width}x{height} pixels at {dpi} DPI");
         Assert.InRange(Math.Abs(width - 340 * dpi / 96.0), 0, 1);
         Assert.InRange(Math.Abs(height - 360 * dpi / 96.0), 0, 1);
         CheckLogLifetime(app, automation, window);
         await CheckLockedSaveAsync(file, async () =>
         {
            Find(window, "Quit").AsButton().Invoke();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal(0, process.ExitCode);
         });
         output.WriteLine("Restart - compact bounds and volume restored, ready without playback");
         output.WriteLine("Activity log - two requests, one live window, released on Quit");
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



   /// <summary>Keep the real log window open through Quit. Observe its text without exporting device details.</summary>
   private static void CheckLogLifetime(Application app, UIA3Automation automation, Window player, Action<Window, AutomationElement>? inspect = null)
   {
      nint? original = null;
      for(int request = 1; request <= 2; ++request)
      {
         Button settings = Find(player, "Settings").AsButton();
         settings.Focus();
         settings.Invoke();
         FindInPlayer(app, automation, "ActivityLog").AsMenuItem().Invoke();
         Window viewer = LogViewer(app, automation);
         Assert.True(Retry.WhileFalse(() => viewer.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Normal,
            TimeSpan.FromSeconds(3)).Success, "Selecting Activity log left the existing window minimized.");
         AutomationElement log = LogText(viewer);
         int count = request;
         Assert.True(Retry.WhileFalse(() => log.Name.Split("Selected Activity log.", StringSplitOptions.None).Length == count + 1,
            TimeSpan.FromSeconds(6), ignoreException: true).Success, "Activity log did not follow the menu requests.");
         nint handle = viewer.Properties.NativeWindowHandle.Value;
         Assert.NotEqual(0, handle);
         original ??= handle;
         Assert.Equal(original.Value, handle);
         if(request == 1)
         {
            inspect?.Invoke(viewer, log);
         }
      }
   }



   /// <summary>Bind the result to the executable that opened the window and its owned runtime files.</summary>
   private WindowsLifecycle ObservePlayer(Process process, string expected)
   {
      string actual = process.MainModule?.FileName ?? throw new InvalidOperationException("The player path is unavailable.");
      Assert.Equal(Path.GetFullPath(expected), actual, ignoreCase: true);
      string directory = Path.GetDirectoryName(actual)!;
      string[] files = ["Unda22.exe", "Unda22.dll", "Unda22.Core.dll", "Unda22.Graphics.dll", "unda22_player.dll", "unda22_engine.dll"];
      foreach(string file in files)
      {
         using FileStream stream = File.OpenRead(Path.Combine(directory, file));
         output.WriteLine($"Player {file} {Convert.ToHexString(SHA256.HashData(stream))}");
      }
      return new WindowsLifecycle(process);
   }



   /// <summary>Check the normal exit path after all native handles have been released.</summary>
   private async Task CheckExitAsync(WindowsLifecycle? lifecycle, string file, ProcessStartInfo start, System.Drawing.Rectangle expected)
   {
      if(lifecycle is null)
      {
         return;
      }
      lifecycle.WaitForIcon(present: false);
      output.WriteLine("Tray registration - present, removed, restored, released on Quit");
      using var document = JsonDocument.Parse(File.ReadAllText(file));
      Assert.Equal(35, document.RootElement.GetProperty("Volume").GetDouble());
      await CheckRestartAsync(start, expected, document.RootElement.GetProperty("Bounds"), file);
   }



   /// <summary>Require silent startup and no progress even after interacting with the player.</summary>
   internal static void RunQuietPlayer(ProcessStartInfo start, string version, string title, Action<Window> inspect)
   {
      RunIsolatedPlayer(start, version, title, window =>
      {
         inspect(window);
         Assert.Equal("Ready", Find(window, "Status").Name);
         Assert.Equal("Play", Find(window, "Transport").Name);
         Assert.Equal("Elapsed listening time 0:00:00", Find(window, "Elapsed").Name);
      });
   }



   /// <summary>Attach to the newly created process by ID. Never signal an already running copy.</summary>
   internal static void RunIsolatedPlayer(ProcessStartInfo start, string version, string title, Action<Window> inspect)
   {
      using var automation = new UIA3Automation();
      RequireIdleChannel(version);
      using Process process = Process.Start(start) ?? throw new InvalidOperationException("Player did not start.");
      try
      {
         using var app = Application.Attach(process.Id);
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(12)) ?? throw new InvalidOperationException("No player window.");
         Assert.Equal(title, window.Title);
         WindowsLifecycle.ShowForInspection(process, window.Properties.NativeWindowHandle.Value);
         inspect(window);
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



   /// <summary>Keep per-run settings and performance counters separate from the installed profiles.</summary>
   internal static ProcessStartInfo IsolatedLaunch(string exe, DirectoryInfo profile)
   {
      var start = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
      start.Environment["UNDA22_DATA_DIR"] = profile.FullName;
      start.Environment["UNDA22_DEV_DATA_DIR"] = profile.FullName;
      start.Environment["UNDA22_NIGHTLY_DATA_DIR"] = profile.FullName;
      start.Environment["UNDA22_TRACE"] = Environment.GetEnvironmentVariable("UNDA22_LIVE_TEST");
      return start;
   }



   /// <summary>Read the accessible clock during a short live playback test.</summary>
   private static TimeSpan ListeningTime(Window window, string id = "Elapsed")
   {
      const string Prefix = "Elapsed listening time ";
      string label = Find(window, id).Name;
      Assert.StartsWith(Prefix, label, StringComparison.Ordinal);
      return TimeSpan.ParseExact(label[Prefix.Length..], @"h\:mm\:ss", CultureInfo.InvariantCulture);
   }



   /// <summary>Require one activation per gesture, including a double-click without a preceding single click.</summary>
   private nint CheckTrayActivation(Process process, Window window, WindowsLifecycle signals, string file, string expectedMove, bool requireForeground)
   {
      const string Showing = "Window · Showing the player.";
      nint handle = window.Properties.NativeWindowHandle.Value;
      IWindowPattern pattern = window.Patterns.Window.Pattern;
      int expected = CountEvents(file, Showing);
      foreach(TrayGesture gesture in new[] { TrayGesture.DoubleClickNotification, TrayGesture.DoubleClick })
      {
         HidePlayer(process, window);
         signals.ClickTray(gesture);
         ExpectPlayer(process, handle, gesture.ToString(), requireForeground);
         Assert.Equal(++expected, CountEvents(file, Showing));
         if(gesture is TrayGesture.DoubleClickNotification)
         {
            continue;
         }

         signals.RecreateTaskbar(() =>
         {
            pattern.Close();
            Assert.True(Retry.WhileFalse(() => pattern.WindowVisualState.Value == WindowVisualState.Minimized
               && VisibleHandle(process) == handle, TimeSpan.FromSeconds(3)).Success, "Closing without an icon must leave a taskbar window.");
         });
         signals.ClickTray(gesture);
         Assert.True(Retry.WhileFalse(() => pattern.WindowVisualState.Value == WindowVisualState.Normal
            && VisibleHandle(process) == handle && (!requireForeground || WindowsLifecycle.GetForegroundWindow() == handle),
            TimeSpan.FromSeconds(6)).Success, $"{gesture} did not restore the minimized player.");
         Assert.Equal(++expected, CountEvents(file, Showing));
      }
      HidePlayer(process, window);
      Window mini = OpenMini(process, window, signals);
      nint miniHandle = mini.Properties.NativeWindowHandle.Value;
      Assert.Equal(expectedMove, Find(mini, "MiniMove").Name);
      Assert.Equal("Play", Find(mini, "MiniTransport").Name);
      Assert.Equal(expected, CountEvents(file, Showing));
      Find(mini, "MiniVolume").AsSlider().Value = 27;
      Assert.True(VisibleHandle(process) == miniHandle, "Changing volume dismissed the mini player.");
      Find(mini, "OpenPlayer").AsButton().Invoke();
      ExpectPlayer(process, handle, "Mini player Open", requireForeground);
      Slider volume = Find(window, "Volume").AsSlider();
      Assert.Equal(27, volume.Value);
      volume.Value = 35;
      Assert.True(Retry.WhileFalse(() => volume.Value == 35, TimeSpan.FromSeconds(2)).Success);
      Assert.Equal(++expected, CountEvents(file, Showing));
      output.WriteLine(requireForeground ? "Tray activation - single opens mini, double restores foreground, one transport" :
         "Tray callback - single opens mini, double restores original window, one transport");
      return miniHandle;
   }



   /// <summary>Closing must hide the window and leave the same process running.</summary>
   internal static void HidePlayer(Process process, Window window)
   {
      window.Patterns.Window.Pattern.Close();
      Assert.True(Retry.WhileFalse(() => VisibleHandle(process) == 0, TimeSpan.FromSeconds(3)).Success);
      Assert.False(process.HasExited);
   }



   /// <summary>Allow for the Windows double-click interval before a single click is delivered.</summary>
   private static void ExpectPlayer(Process process, nint handle, string action, bool requireForeground = true)
   {
      Assert.NotEqual(0, handle);
      Assert.True(Retry.WhileFalse(() => VisibleHandle(process) == handle && (!requireForeground || WindowsLifecycle.GetForegroundWindow() == handle),
         TimeSpan.FromSeconds(6)).Success, $"{action} did not reopen the original player with the expected activation.");
   }



   /// <summary>Validate close to tray and prove reopening reuses the original player.</summary>
   private static async Task Reopen(Process process, ProcessStartInfo start, Window window, PresentationProbe? probe)
   {
      nint handle = process.MainWindowHandle;
      TimeSpan beforeTray = probe is null ? TimeSpan.Zero : ListeningTime(window);
      HidePlayer(process, window);
      var signals = new WindowsLifecycle(process);
      signals.RecreateTaskbar();
      if(probe is not null)
      {
         await probe.VerifyTray();
         signals.ClickTray(TrayGesture.DoubleClickNotification);
      }
      else
      {
         using Process reopen = Process.Start(start) ?? throw new InvalidOperationException("Reactivation failed.");
         Assert.True(reopen.WaitForExit(10000));
         Assert.Equal(0, reopen.ExitCode);
      }
      ExpectPlayer(process, handle, probe is null ? "Second launch" : "Tray double-click");
      if(probe is not null)
      {
         await probe.VerifyAudioOnly();
         Assert.True(ListeningTime(window) > beforeTray, "Playback time did not advance across the tray transition.");
      }
   }



   /// <summary>Discard the previous native handle before checking visibility after a tray transition.</summary>
   private static nint VisibleHandle(Process process)
   {
      process.Refresh();
      return process.MainWindowHandle;
   }



   /// <summary>Simulate an incomplete installation in a private temporary directory.</summary>
   internal static string IncompleteCopy(string exe, DirectoryInfo root, string missing)
   {
      string source = Path.GetDirectoryName(exe)!;
      Assert.True(File.Exists(Path.Combine(source, missing)));
      string target = root.CreateSubdirectory("player").FullName;
      foreach(string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
      {
         if(!string.Equals(Path.GetFileName(file), missing, StringComparison.OrdinalIgnoreCase))
         {
            string destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
         }
      }
      return Path.Combine(target, Path.GetFileName(exe));
   }
}
