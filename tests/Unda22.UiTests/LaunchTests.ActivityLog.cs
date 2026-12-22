/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;


namespace Unda22.UiTests;

/// <summary>Validate the activity log through the installed shell.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Use a private profile and never write the viewer's device details to test output.</summary>
   [Fact]
   public void RestoresAndFiltersActivityLog()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      AppInfo product = Distribution.Identity(version);
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-activity-");
      try
      {
         File.WriteAllText(Path.Combine(profile.FullName, "settings.json"),
            """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         var log = new FileActivityLog(Path.Combine(profile.FullName, "logs"), product.Id);
         RunIsolatedPlayer(IsolatedLaunch(exe, profile), version, product.DisplayName, player =>
         {
            using var automation = new UIA3Automation();
            using var app = Application.Attach(player.Properties.ProcessId.Value);
            CheckLogLifetime(app, automation, player, (viewer, text) =>
            {
               CheckLogControls(player, viewer, text, log);
               IWindowPattern window = viewer.Patterns.Window.Pattern;
               window.SetWindowVisualState(WindowVisualState.Minimized);
               Assert.True(Retry.WhileFalse(() => window.WindowVisualState.Value == WindowVisualState.Minimized).Success);
            });
            output.WriteLine("Activity log - Follow, multiline errors, restored one window, two menu requests");
         });
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Locate the separate viewer for this player instance.</summary>
   private static Window LogViewer(Application app, UIA3Automation automation) =>
      Retry.WhileNull(() => app.GetAllTopLevelWindows(automation).SingleOrDefault(window =>
         window.Name.EndsWith(" — Activity log", StringComparison.Ordinal)), TimeSpan.FromSeconds(5), ignoreException: true).Result
         ?? throw new InvalidOperationException("Expected one Activity log window in the player process.");



   /// <summary>AppKit 0.1.0 exposes the text but has no LogText automation id. Match the player's own menu entry.</summary>
   private static AutomationElement LogText(Window viewer) =>
      Retry.WhileNull(() => viewer.FindAllDescendants().FirstOrDefault(element =>
         element.Name.Contains("Selected Activity log.", StringComparison.Ordinal)), TimeSpan.FromSeconds(5), ignoreException: true).Result
         ?? throw new InvalidOperationException("The Activity log did not expose the menu entry.");



   /// <summary>Follow can pause reading without pausing playback. Errors keep their continuation lines.</summary>
   private void CheckLogControls(Window player, Window viewer, AutomationElement text, FileActivityLog log)
   {
      ITogglePattern follow = Toggle("Follow");
      ITogglePattern errors = Toggle("Errors only");
      Assert.Equal(ToggleState.On, follow.ToggleState.Value);
      Assert.Equal(ToggleState.Off, errors.ToggleState.Value);
      Assert.True(Shows("Music · Blue Hour"));
      bool live = string.Equals(Environment.GetEnvironmentVariable("UNDA22_LIVE_TEST"), "1", StringComparison.Ordinal);
      if(live)
      {
         Assert.Equal(0, Find(player, "Volume").AsSlider().Value);
         Find(player, "Transport").AsButton().Invoke();
         WaitFor(() => Shows("WASAPI active") && Shows("Buffer · Stream"), "Live stream and buffer");
      }
      follow.Toggle();
      WaitFor(() => follow.ToggleState.Value == ToggleState.Off, "Pause Follow");
      TimeSpan before = ListeningTime(player);
      log.Error("Test output failed.", new InvalidOperationException("Test driver details."));
      log.Info("Test output restored.");
      Assert.False(Retry.WhileFalse(() => Shows("Test output restored."), TimeSpan.FromMilliseconds(1300)).Success);
      if(live)
      {
         Assert.True(ListeningTime(player) > before, "Playback must advance with Follow paused.");
         output.WriteLine("Muted playback - WASAPI and buffer visible, clock advanced with Follow paused");
      }
      follow.Toggle();
      WaitFor(() => Shows("Test output restored."), "Resume Follow");
      errors.Toggle();
      WaitFor(() => Shows("Test output failed.") && Shows("Test driver details.") &&
         !Shows("Test output restored.") && !Shows("Music · Blue Hour"), "Errors only");
      errors.Toggle();
      WaitFor(() => Shows("Test output restored.") && Shows("Music · Blue Hour"), "Restore all entries");

      ////////////////////////////////////////////////////////
      // Change one setting through its automation pattern. //
      ////////////////////////////////////////////////////////
      ITogglePattern Toggle(string name) => viewer.FindFirstDescendant(cf => cf.ByName(name))?.Patterns.Toggle.Pattern
         ?? throw new InvalidOperationException("Missing log control " + name);
      //////////////////////////////////////////////////
      // Check whether the expected entry is visible. //
      //////////////////////////////////////////////////
      bool Shows(string part) => text.Name.Contains(part, StringComparison.Ordinal);
      //////////////////////////////////////////////////////
      // Wait for the viewer to reflect the latest event. //
      //////////////////////////////////////////////////////
      static void WaitFor(Func<bool> ready, string reason) =>
         Assert.True(Retry.WhileFalse(ready, TimeSpan.FromSeconds(4)).Success, reason);
   }
}
