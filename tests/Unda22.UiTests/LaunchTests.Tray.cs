/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Windows.System;


namespace Unda22.UiTests;

public sealed partial class LaunchTests
{
   /// <summary>Exercise this player's registered shell icon without starting audio or requiring another channel to exit.</summary>
   [Fact]
   public void RestoresOneQuietPlayerFromTray()
   {
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-tray-");
      try
      {
         string file = Path.Combine(profile.FullName, "settings.json");
         File.WriteAllText(file, """{"Volume":17,"ShowSplashScreen":false,"CheckForUpdatesOnStartup":false,"Visual":null}""");
         WindowsLifecycle? icon = null;
         RunQuietPlayer(IsolatedLaunch(exe, profile), version, Distribution.Identity(version).DisplayName, window =>
         {
            using var process = Process.GetProcessById(window.Properties.ProcessId.Value);
            icon = ObservePlayer(process, exe);
            icon.WaitForIcon(present: true);
            // A callback without physical input can restore the window without being allowed to take desktop focus.
            nint mini = CheckTrayActivation(process, window, icon, file, "Move on", requireForeground: false);
            CheckMiniDismissal(process, window, icon, file, mini);
         });
         Assert.NotNull(icon);
         icon.WaitForIcon(present: false);
         using var saved = JsonDocument.Parse(File.ReadAllText(file));
         Assert.Equal(35, saved.RootElement.GetProperty("Volume").GetDouble());
         Assert.Equal(0, CountEvents(file, "Transport · Starting"));
         output.WriteLine("Tray exit - icon removed, volume saved, no playback");
      }
      finally
      {
         Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
      }
   }



   /// <summary>Wait for the registered icon's single-click action to open a separate window in this process.</summary>
   private static Window OpenMini(Process process, Window player, WindowsLifecycle icon)
   {
      nint main = player.Properties.NativeWindowHandle.Value;
      nint handle = 0;
      icon.ClickTray(WindowsLifecycle.TrayGesture.SingleClick);
      Assert.True(Retry.WhileFalse(() => (handle = VisibleHandle(process)) != 0 && handle != main,
         TimeSpan.FromSeconds(6)).Success, "Single click did not show a mini player.");
      Window mini = player.Automation.FromHandle(handle).AsWindow();
      Assert.Equal(process.Id, mini.Properties.ProcessId.Value);
      return mini;
   }



   /// <summary>Reopen the same mini window after each dismissal. Direct Escape only to its focused child.</summary>
   private void CheckMiniDismissal(Process process, Window player, WindowsLifecycle icon, string file, nint handle)
   {
      const string Showing = "Window · Showing the player.";
      const string ShowingMini = "Window · Showing the mini player.";
      int full = CountEvents(file, Showing);
      int mini = CountEvents(file, ShowingMini);
      nint main = player.Properties.NativeWindowHandle.Value;
      HidePlayer(process, player);
      foreach(string gesture in new[] { "Escape", "Dismiss", "Close" })
      {
         Window deck = OpenMini(process, player, icon);
         Assert.Equal(handle, deck.Properties.NativeWindowHandle.Value);
         Assert.Equal(35, Find(deck, "MiniVolume").AsSlider().Value);
         Assert.Equal("Play", Find(deck, "MiniTransport").Name);
         Assert.Equal("Ready", Find(deck, "MiniStatus").Name);
         Assert.False(Find(deck, "MiniStay").IsOffscreen);
         Assert.False(Find(deck, "MiniMove").IsOffscreen);
         if(gesture is "Escape")
         {
            Find(deck, "MiniTransport").Focus();
            icon.Press(handle, VirtualKey.Escape);
         }
         else if(gesture is "Dismiss")
         {
            Find(deck, "DismissMini").AsButton().Invoke();
         }
         else
         {
            deck.Patterns.Window.Pattern.Close();
         }
         Assert.True(Retry.WhileFalse(() => VisibleHandle(process) == 0, TimeSpan.FromSeconds(3)).Success, gesture);
         Assert.False(process.HasExited);
         Assert.Equal(++mini, CountEvents(file, ShowingMini));
         Assert.Equal(full, CountEvents(file, Showing));
      }
      icon.ClickTray(WindowsLifecycle.TrayGesture.DoubleClick);
      ExpectPlayer(process, main, "Double-click after mini dismissal", requireForeground: false);
      Assert.Equal(full + 1, CountEvents(file, Showing));
      Assert.Equal(mini, CountEvents(file, ShowingMini));
      output.WriteLine("Tray dismissal - Escape, Dismiss and Close reuse one mini player");
   }
}
