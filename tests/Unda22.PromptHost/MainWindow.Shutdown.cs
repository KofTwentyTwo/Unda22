/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;


namespace Unda22;

/// <summary>Exercise shutdown paths without leaving a real tray application running.</summary>
public sealed partial class MainWindow
{
   /// <summary>Count attempts to hide the player during shutdown.</summary>
   private int _trayDismissals;



   /// <summary>Check that shell integration is retired exactly once.</summary>
   private int _retirements;



   /// <summary>Simulate hiding the window while the session survives.</summary>
   private void DismissToTray(AppWindow sender)
   {
      _trayDismissals++;
      sender.Hide();
   }



   /// <summary>Retire the test shell during explicit shutdown.</summary>
   private void RetireShell()
   {
      QuitButton.Click -= OnQuit;
      _retirements++;
   }



   /// <summary>Hold the final check open without a network request, helper, tray icon or audio endpoint.</summary>
   private async Task CheckShutdownAsync(string report, bool staged)
   {
      using var lifetime = new CancellationTokenSource();
      var check = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      _automaticCheck = check.Task;
      _startupCheck = lifetime;
      _updatePrompt = null;
      AppWindow.Closing += OnClosing;
      QuitButton.Click += OnQuit;
      Closed += (_, _) => ClosePlayer();
      if(staged)
      {
         _pendingUpdate = new PendingUpdate(new UpdateOffer(1, "1.0.0-nightly.20261218", "", "", "", Guid.Empty, 1, "", 1, ""));
         await CheckUpdateMenusAsync(_pendingUpdate);
      }
      const uint WindowClose = 0x0010;
      nint window = WinRT.Interop.WindowNative.GetWindowHandle(this);
      SendMessageW(window, WindowClose, 0, 0);
      if(_closed || AppWindow.IsVisible || _trayDismissals != 1 || !Model.IsPlaying || lifetime.IsCancellationRequested)
      {
         throw new InvalidOperationException("Ordinary close interrupted playback or the startup check.");
      }
      AppWindow.Show(activateWindow: false);
      Model.Volume = 37;
      Task quit = QuitAsync();
      if(_pendingUpdate is { } pending)
      {
         await QuitAsync();
         if(quit.IsCompleted || _closed || AppWindow.IsVisible || Model.HasEngine || Model.IsPlaying ||
            Model.MediaKeysEnabled || Model.ToggleCommand.CanExecute(null) || _retirements != 1 || _store.Load().Volume != 37)
         {
            throw new InvalidOperationException("Quit left the listening session active while waiting for the updater.");
         }
         SendMessageW(window, WindowClose, 0, 0);
         if(_closed || _trayDismissals != 1 || lifetime.IsCancellationRequested || pending.TryInstallOnQuit())
         {
            throw new InvalidOperationException("The pending update was canceled or left unclaimed.");
         }
         check.SetResult();
      }
      else if(!quit.IsCompleted)
      {
         throw new InvalidOperationException("Quit waited for an unfinished download.");
      }
      await quit;
      if(!_closed || !lifetime.IsCancellationRequested || _retirements != 1 || Model.HasEngine || _store.Load().Volume != 37)
      {
         throw new InvalidOperationException("Shutdown did not release the session and save preferences exactly once.");
      }
      File.WriteAllLines(report, [staged ? "stopped before handoff" : "download canceled"]);
   }



   /// <summary>Deliver lifecycle messages to the fixture window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint SendMessageW(nint window, uint message, nuint wParam, nint lParam);
}
