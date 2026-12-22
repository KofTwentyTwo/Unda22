/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;


namespace Unda22.UiTests;

/// <summary>Check the saved visual choice across player restarts.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Confirm that a healthy full-screen scene releases its native window before quitting the player.</summary>
   [Fact]
   [Trait("Category", "FullScreen")]
   public void ReleasesFullScreenWindowAfterExit()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-scene-");
      try
      {
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, """{"Volume":0,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         RunQuietPlayer(IsolatedLaunch(exe, profile), version, Distribution.Identity(version).DisplayName, window =>
         {
            using var automation = new UIA3Automation();
            using var process = Application.Attach(window.Properties.ProcessId.Value);
            using var player = Process.GetProcessById(window.Properties.ProcessId.Value);
            WindowsLifecycle windows = ObservePlayer(player, exe);
            nint handle = window.Properties.NativeWindowHandle.Value;
            Button visuals = Find(window, "Visuals").AsButton();
            windows.RequireOnlyPlayerWindow(handle);
            // The inspection harness pins the player above other windows, including its own presentation.
            WindowsLifecycle.ShowForInspection(player, handle, topmost: false);
            Window display = OpenDisplay(process, automation, visuals);
            Assert.NotEqual(handle, display.Properties.NativeWindowHandle.Value);
            CheckMeterPixels(process, automation, display, visuals, windows);
            Find(display, "ExitVisuals").AsButton().Invoke();
            ExpectVisual(visuals, null);
            windows.RequireOnlyPlayerWindow(handle);
         });
         Assert.Equal(1, CountEvents(file, "The first Blue Hour frame was presented."));
         Assert.Equal(0, CountEvents(file, "Transport · Starting"));
         output.WriteLine("Full screen - Blue Hour frame, original window, quiet exit");
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Never seed a visual preference. Let the real picker and Quit determine each restart.</summary>
   [Fact]
   public void RestoresVisualsInPlayerOnStartup()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      string title = Distribution.Identity(version).DisplayName;
      foreach(bool splash in new[] { true, false })
      {
         DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-visual-");
         try
         {
            string file = Path.Combine(profile.FullName, "settings.json");
            File.WriteAllText(file, splash
               ? """{"Volume":0,"CheckForUpdatesOnStartup":false}"""
               : """{"Volume":0,"CheckForUpdatesOnStartup":false,"ShowSplashScreen":false}""");
            ProcessStartInfo start = IsolatedLaunch(exe, profile);
            start.Environment["UNDA22_TRACE"] = "1";
            var probe = new PresentationProbe(profile.FullName, output);
            if(splash)
            {
               Launch("Blue Hour");
            }
            else
            {
               Launch("Blue Hour", "Spectrum");
               Launch("Hi-Fi Spectrum", "StereoVu");
               Launch("Stereo VU", "Off");
               Launch(null);
            }
            Assert.Equal(splash ? 1 : 0, CountEvents(file, "Startup · Showing the Blue Hour splash."));
            Assert.Equal(splash ? 1 : 0, CountEvents(file, "Visuals · Blue Hour eclipse presented in the splash."));
            Assert.Equal(0, CountEvents(file, " · Full screen."));
            Assert.Equal(0, CountEvents(file, "Transport · Starting"));
            Assert.Equal(0, CountEvents(file, "Transport · Playing"));

            /////////////////////////////////////////////////////
            // Start a fresh process for the selected profile. //
            /////////////////////////////////////////////////////
            void Launch(string? expected, string? next = null)
            {
               int binds = CountEvents(file, "Visuals · Bound Direct3D surface");
               RunQuietPlayer(start, version, title, window =>
               {
                  if(splash)
                  {
                     Assert.True(Retry.WhileFalse(() => CountEvents(file, "Startup · Player shown.") == 1,
                        TimeSpan.FromSeconds(8)).Success, "The splash did not dismiss automatically.");
                  }
                  InspectStartup(window, probe, expected, next);
               });
               if(expected is null)
               {
                  Assert.Equal(binds, CountEvents(file, "Visuals · Bound Direct3D surface"));
               }
               output.WriteLine($"Startup {(splash ? "splash" : "direct")} - {expected ?? "Off"}");
            }
         }
         finally
         {
            Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
         }
      }
   }



   /// <summary>Check the presentation and destination before changing the next launch's style.</summary>
   private static void InspectStartup(Window window, PresentationProbe probe, string? expected, string? next)
   {
      Button visuals = Find(window, "Visuals").AsButton();
      ExpectVisual(visuals, expected is null ? null : expected + " · In player");
      long draws = probe.VerifyQuietSurface(expected is not null);
      using var automation = new UIA3Automation();
      using var process = Application.Attach(window.Properties.ProcessId.Value);
      Assert.DoesNotContain(process.GetAllTopLevelWindows(automation),
         candidate => candidate.FindFirstDescendant(cf => cf.ByAutomationId("ExitVisuals")) is not null);
      if(next is not null)
      {
         Choose(process, automation, visuals, next);
         probe.VerifyQuietSurface(next is not "Off", draws);
      }
   }
}
