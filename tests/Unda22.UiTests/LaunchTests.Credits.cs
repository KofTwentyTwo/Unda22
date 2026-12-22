/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Windows.System;


namespace Unda22.UiTests;

/// <summary>Exercise the real Settings and About controls without navigating away.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Open the credits from a quiet session and return using Escape.</summary>
   [Fact]
   public void ReadsCreditsByKeyboard()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-credits-");
      try
      {
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         RunQuietPlayer(IsolatedLaunch(exe, profile), version, Distribution.Identity(version).DisplayName, window =>
         {
            using var automation = new UIA3Automation();
            using var process = Application.Attach(window.Properties.ProcessId.Value);
            using var player = Process.GetProcessById(window.Properties.ProcessId.Value);
            var keys = new WindowsLifecycle(player);
            nint handle = window.Properties.NativeWindowHandle.Value;
            Find(window, "Settings").Focus();
            keys.Press(handle, VirtualKey.Enter);
            foreach(string id in new[] { "Support", "Issues", "ReportIssue", "ActivityLog", "About" })
            {
               AutomationElement item = FindInPlayer(process, automation, id);
               Assert.True(item.IsEnabled && item.Properties.IsKeyboardFocusable.Value, id);
            }
            FindInPlayer(process, automation, "About").Focus();
            keys.Press(handle, VirtualKey.Enter);
            Assert.Equal("https://kof22.com/about", Find(window, "AboutAuthor").Properties.HelpText.Value);
            Assert.Equal("https://kof22.com/", Find(window, "AboutBrand").Properties.HelpText.Value);
            AutomationElement credits = Find(window, "Credits");
            credits.Focus();
            keys.Press(handle, VirtualKey.Enter);
            AutomationElement sheet = Retry.WhileNull(() => process.GetAllTopLevelWindows(automation)
               .SelectMany(candidate => candidate.FindAllDescendants(cf => cf.ByName("Credits and licenses")))
               .FirstOrDefault(item => item.Patterns.Scroll.IsSupported), TimeSpan.FromSeconds(4)).Result
               ?? throw new InvalidOperationException("Missing credits sheet.");
            CheckLicenseText(sheet, keys, handle, version);
            keys.Press(handle, VirtualKey.Escape);
            Assert.True(Retry.WhileFalse(() => credits.Properties.HasKeyboardFocus.ValueOrDefault).Success, "Escape to credits");
            keys.Press(handle, VirtualKey.Escape);
            Assert.True(Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AboutOverlay"))
               is null or { IsOffscreen: true }).Success);
            Assert.False(Find(window, "Settings").IsOffscreen);
         });
         Assert.Equal(0, CountEvents(file, "Transport · Starting"));
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Check the public license and reach the final component with keyboard navigation.</summary>
   private void CheckLicenseText(AutomationElement sheet, WindowsLifecycle keys, nint handle, string version)
   {
      AutomationElement[] labels = sheet.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text));
      Assert.True(labels.Length > 2, "Expected copyright, heading and component credits.");
      Assert.Contains("James Maes", labels[0].Name, StringComparison.Ordinal);
      Assert.Contains("MIT", labels[0].Name, StringComparison.Ordinal);
      Assert.Equal("Open source components", labels[1].Name);
      Assert.Equal(Distribution.Identity(version).Attributions.Select(item => $"{item.Name}  ·\u00A0{item.License}"),
         labels.Skip(2).Select(label => label.Name), StringComparer.Ordinal);
      Assert.True(Retry.WhileFalse(() => sheet.Properties.HasKeyboardFocus.ValueOrDefault).Success, "Credits sheet initial focus");
      for(int page = 0; page < labels.Length && sheet.Patterns.Scroll.Pattern.VerticalScrollPercent.Value is >= 0 and < 99; page++)
      {
         double position = sheet.Patterns.Scroll.Pattern.VerticalScrollPercent.Value;
         keys.Press(handle, VirtualKey.PageDown);
         Assert.True(Retry.WhileFalse(() => sheet.Patterns.Scroll.Pattern.VerticalScrollPercent.Value > position,
            TimeSpan.FromSeconds(2)).Success, "Credits did not scroll");
      }
      Assert.False(labels[^1].IsOffscreen);
      output.WriteLine($"Credits reached the last of {labels.Length - 2} components.");
   }
}
