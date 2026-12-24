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

/// <summary>Check that the tray and main window share one transport.</summary>
public sealed partial class LaunchTests
{
   /// <summary>Follow a muted held passage across both windows without sending system-wide media keys.</summary>
   [Fact]
   [Trait("Category", "TrayPlayback")]
   public void KeepsListeningTimeThroughTrayPlayback()
   {
      Assert.Equal("1", Environment.GetEnvironmentVariable("UNDA22_LIVE_TEST"));
      string exe = Environment.GetEnvironmentVariable("K22_UITEST_EXE") ?? throw new InvalidOperationException("Missing player.");
      string version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? throw new InvalidOperationException("Missing version.");
      foreach(int rate in new[] { 48000, 96000 })
      {
         DirectoryInfo profile = Directory.CreateTempSubdirectory("unda22-clock-");
         try
         {
            string file = Path.Combine(profile.FullName, "settings.json");
            File.WriteAllText(file, JsonSerializer.Serialize(new
            {
               Volume = 0,
               ReferenceRate = rate == 96000,
               ShowSplashScreen = false,
               CheckForUpdatesOnStartup = false,
               Visual = (int?)null,
            }));
            var probe = new PresentationProbe(profile.FullName, output);
            WindowsLifecycle? icon = null;
            ProcessStartInfo start = IsolatedLaunch(exe, profile);
            RunIsolatedPlayer(start, version, Distribution.Identity(version).DisplayName, window =>
            {
               using var process = Process.GetProcessById(window.Properties.ProcessId.Value);
               icon = ObservePlayer(process, exe);
               icon.WaitForIcon(present: true);
               CheckTrayClock(process, window, icon, probe, rate);
               CheckMiniRelaunch(process, window, icon, start);
            });
            Assert.NotNull(icon);
            icon.WaitForIcon(present: false);
            Assert.Equal(1, CountEvents(file, $"synth ready at {rate} Hz"));
            Assert.Equal(1, CountEvents(file, "Output interrupted at frame"));
            Assert.Equal(1, CountEvents(file, "WASAPI recovered"));
            output.WriteLine($"Clock {rate} Hz - held, paused, interrupted, restored, resumed, no clock announcements");
         }
         finally
         {
            Retry.WhileException(() => profile.Delete(recursive: true), TimeSpan.FromSeconds(5), throwOnTimeout: true);
         }
      }
   }



   /// <summary>Check both UI Automation trees against the same transport as it moves between windows.</summary>
   private void CheckTrayClock(Process process, Window player, WindowsLifecycle icon, PresentationProbe probe, int rate)
   {
      nint main = player.Properties.NativeWindowHandle.Value;
      using var announcements = new LiveRegionProbe(player);
      Assert.Equal(TimeSpan.Zero, ListeningTime(player));
      Assert.Equal("Unmute", Find(player, "Mute").Name);
      Assert.Equal(0, Find(player, "Volume").AsSlider().Value);
      Find(player, "Stay").AsButton().Invoke();
      Button play = Find(player, "Transport").AsButton();
      System.Drawing.Rectangle bounds = play.BoundingRectangle;
      play.Invoke();
      Assert.True(Retry.WhileFalse(() => ListeningTime(player) > TimeSpan.Zero, TimeSpan.FromSeconds(6)).Success);
      Assert.Equal(bounds, play.BoundingRectangle);
      TimeSpan before = ListeningTime(player);
      HidePlayer(process, player);
      Window mini = OpenMini(process, player, icon);
      using var miniAnnouncements = new LiveRegionProbe(mini);
      Assert.Equal(0, Find(mini, "MiniVolume").AsSlider().Value);
      Assert.True(Retry.WhileFalse(() => Find(mini, "MiniStay").Name is "Release" && ListeningTime(mini, "MiniElapsed") > before,
         TimeSpan.FromSeconds(7)).Success, "The held passage did not advance in the tray.");
      Button transport = Find(mini, "MiniTransport").AsButton();
      Assert.Equal("Pause", transport.Name);
      transport.Invoke();
      Assert.True(Retry.WhileFalse(() => Find(mini, "MiniStatus").Name is "Paused", TimeSpan.FromSeconds(3)).Success);
      TimeSpan paused = VerifyStoppedClock(mini, probe, rate);
      Assert.True(paused > before);
      transport.Invoke();
      Assert.True(Retry.WhileFalse(() => ListeningTime(mini, "MiniElapsed") > paused, TimeSpan.FromSeconds(5)).Success);
      icon.AutomaticWake(main);
      Assert.True(Retry.WhileFalse(() => Find(mini, "MiniStatus").Name.Contains(PlayerViewModel.OutputAdvice, StringComparison.Ordinal),
         TimeSpan.FromSeconds(3)).Success);
      TimeSpan interrupted = VerifyStoppedClock(mini, probe, rate);
      Assert.True(interrupted > paused);
      Assert.Equal("Play", transport.Name);
      miniAnnouncements.ExpectSilentClock(Find(mini, "MiniElapsed"));
      Find(mini, "OpenPlayer").AsButton().Invoke();
      ExpectPlayer(process, main, "Restore interrupted performance", requireForeground: false);
      Assert.Equal(interrupted, ListeningTime(player));
      Assert.Equal("Release", Find(player, "Stay").Name);
      Assert.Equal("Unmute", Find(player, "Mute").Name);
      play.Invoke();
      Assert.True(Retry.WhileFalse(() => ListeningTime(player) > interrupted, TimeSpan.FromSeconds(5)).Success);
      Assert.Equal(bounds, play.BoundingRectangle);
      announcements.ExpectSilentClock(Find(player, "Elapsed"));
   }



   /// <summary>Launching from a shortcut while the mini player is open must return to the same performance.</summary>
   private void CheckMiniRelaunch(Process process, Window player, WindowsLifecycle icon, ProcessStartInfo start)
   {
      nint main = player.Properties.NativeWindowHandle.Value;
      TimeSpan before = ListeningTime(player);
      HidePlayer(process, player);
      Window mini = OpenMini(process, player, icon);
      nint handle = mini.Properties.NativeWindowHandle.Value;

      // The main window can return while a second top-level window is still visible.
      bool MiniVisible() => player.Automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(process.Id))
         .Any(item => item.Properties.NativeWindowHandle.ValueOrDefault == handle);

      Assert.True(Retry.WhileFalse(() => ListeningTime(mini, "MiniElapsed") > before, TimeSpan.FromSeconds(5)).Success);
      Assert.True(MiniVisible(), "Expected a visible mini player before relaunch.");
      TimeSpan elapsed = ListeningTime(mini, "MiniElapsed");
      using Process second = Process.Start(start) ?? throw new InvalidOperationException("Reactivation failed.");
      Assert.True(second.WaitForExit(10000));
      Assert.Equal(0, second.ExitCode);
      ExpectPlayer(process, main, "Second launch from mini player", requireForeground: false);
      Assert.True(Retry.WhileFalse(() => !MiniVisible(), TimeSpan.FromSeconds(3)).Success,
         "Mini player remained visible after a second launch.");
      Assert.True(ListeningTime(player) >= elapsed);
      Assert.True(Retry.WhileFalse(() => ListeningTime(player) > elapsed, TimeSpan.FromSeconds(5)).Success);
      Assert.Equal("Release", Find(player, "Stay").Name);
      Assert.Equal("Unmute", Find(player, "Mute").Name);
      output.WriteLine($"Second launch restored the original held, muted player from the mini player at {elapsed}.");
   }



   /// <summary>Compare with the actual submitted frame count, independently of the clock text.</summary>
   private TimeSpan VerifyStoppedClock(Window mini, PresentationProbe probe, int rate)
   {
      long position = probe.FrozenTrayPosition(rate, () => ListeningTime(mini, "MiniElapsed"));
      var expected = TimeSpan.FromSeconds(position / rate);
      output.WriteLine($"Frozen at {position} source frames, {rate} Hz, elapsed {expected}.");
      return expected;
   }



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
         Assert.Equal("FLOW", Find(deck, "MiniMode").Name);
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
