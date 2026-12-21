/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;


namespace Unda22;

/// <summary>Coordinate window closure with tray playback and pending updates.</summary>
public sealed partial class MainWindow
{
   /// <summary>Reject concurrent quit requests.</summary>
   private bool _quitting;



   /// <summary>Ignore late callbacks after closure.</summary>
   private bool _closed;



   /// <summary>Distinguish system shutdown from ordinary tray dismissal.</summary>
   private bool _sessionEnded;



   /// <summary>Close any outstanding consent dialog during exit.</summary>
   private UpdatePrompt? _updatePrompt;



   /// <summary>Cancel discovery when leaving the application.</summary>
   private CancellationTokenSource? _startupCheck;



   /// <summary>Retain the verified offer until the user exits.</summary>
   private PendingUpdate? _pendingUpdate;



   /// <summary>Track completion of automatic update work.</summary>
   private Task _automaticCheck = Task.CompletedTask;



   /// <summary>Keep the update dispatcher alive when another close arrives during Quit.</summary>
   private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
   {
      if(!_quitting)
      {
         args.Cancel = true;
         DismissToTray(sender);
      }
      else if(_pendingUpdate is not null && !_automaticCheck.IsCompleted)
      {
         args.Cancel = true;
      }
   }



   /// <summary>Allow keyboard and pointer users to exit directly from the player.</summary>
   private void OnQuit(object sender, RoutedEventArgs args) => Quit();



   /// <summary>Distinguish an intentional exit from ordinary window dismissal.</summary>
   private void Quit() => _ = QuitAsync();



   /// <summary>Complete the explicit quit sequence before tearing down the window.</summary>
   private async Task QuitAsync()
   {
      if(_quitting || _closed)
      {
         return;
      }
      _quitting = true;
      if(_startupCheck is { IsCancellationRequested: false } pending && _pendingUpdate is { } update)
      {
         // Keep only the hidden dispatcher alive for the final verification and helper launch.
         AppWindow.Hide();
         EndSession();
         update.TryInstallOnQuit();
         pending.CancelAfter(TimeSpan.FromSeconds(6));
         await _automaticCheck;
      }
      if(!_closed)
      {
         Close();
      }
   }



   /// <summary>Release the update lifetime only when the window actually closes.</summary>
   private void ClosePlayer()
   {
      if(_closed)
      {
         return;
      }
      _closed = true;
      AppWindow.Closing -= OnClosing;
      _startupCheck?.Cancel();
      _updatePrompt?.Cancel();
      EndSession();
   }



   /// <summary>Retire the listening session only once, even when the window closes after an update.</summary>
   private void EndSession()
   {
      if(_sessionEnded)
      {
         return;
      }
      _sessionEnded = true;
      RetireShell();
      Model.Dispose();
      Activity.Info("Shutdown · Audio, visuals and tray released.");
      SavePreferences();
   }
}
