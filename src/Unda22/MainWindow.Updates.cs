/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;


namespace Unda22;

public sealed partial class MainWindow
{
   private InstalledUpdates? _updates;
   private UpdatePrompt? _updatePrompt;
   private UpdatePreferences? _updatePreferences;
   private ContentDialog? _updateOptions;
   private CancellationTokenSource? _startupCheck;
   private PendingUpdate? _pendingUpdate;
   private Task _automaticCheck = Task.CompletedTask;



   /// <summary>Only expose update actions after cache-only local discovery succeeds.</summary>
   private async void DiscoverUpdates()
   {
      try
      {
         IVelopackLocator locator = VelopackLocator.Current;
         if(locator.IsPortable || locator.CurrentlyInstalledVersion is null)
         {
            Activity.Info("Updates · Portable or source build. Installed update checks are off.");
            return;
         }

         var local = new UpdateInstallation(locator.AppId, locator.Channel, locator.CurrentlyInstalledVersion.ToFullString(),
            Program.Build.Version, locator.IsPortable, Environment.ProcessPath ?? "", locator.UpdateExePath ?? "", locator.PackagesDir ?? "");
         IActivityLog log = Activity;
         _updates = await Task.Run(() => InstalledUpdates.Open(local, log));
         if(!_closed && _updates is not null)
         {
            Activity.Info("Updates · Installed application verified. Update controls enabled.");
            _updatePreferences = CreateUpdatePreferences();
            _updatesItem.Visibility = _automaticItem.Visibility = Visibility.Visible;
            _tray?.EnableUpdates(CheckUpdatesAsync);
            _automaticCheck = CheckQuietlyAsync(_updatePreferences);
            await _automaticCheck;
         }
      }
      catch(Exception)
      {
         Activity.Warning("Updates · Local discovery or startup check unavailable. Playback remains offline.");
      }
   }



   /// <summary>Hold the download until Quit or an approved restart. A tray dismissal leaves playback alone.</summary>
   private async Task CheckQuietlyAsync(UpdatePreferences access)
   {
      using var cancellation = new CancellationTokenSource();
      _startupCheck = cancellation;
      try
      {
         using var feed = new UpdateFeed();
         Activity.Info(_settings.CheckForUpdatesOnStartup ? "Updates · Evaluating startup check." : "Updates · Automatic checks disabled.");
         void Ready(PendingUpdate update)
         {
            _pendingUpdate = update;
            Activity.Info($"Updates · {update.Version} verified. Waiting for Quit or restart.");
            ShowUpdateNotice(update.Version);
         }
         await access.CheckAtStartupAsync(_updates, feed, Activity, cancellation.Token, Ready, LaunchUpdate);
      }
      catch(Exception)
      {
         Activity.Warning("Updates · Automatic update unavailable. The installed version is unchanged.");
      }
      finally
      {
         if(_pendingUpdate is not null && !_closed && !_quitting)
         {
            ShowUpdateNotice(null);
         }
         _pendingUpdate = null;
         _startupCheck = null;
      }
   }



   private void ShowUpdateNotice(string? version)
   {
      _updatesItem.Text = version is null ? "Check for updates…" : $"Install {version} now…";
      Gear.Glyph = version is null ? "\uE713" : "\uE896";
      AutomationProperties.SetName(SettingsButton, version is null ? "Settings" : "Settings, update available");
      Explain(SettingsButton, version is null ? "Personalize the player, read the listening guide or get help." :
         $"Unda22 {version} is available. It will install when you quit.");
   }



   private async void OnUpdates(object sender, RoutedEventArgs args) => await CheckUpdatesAsync();



   /// <summary>A single shared dialog owns the listener's decision, including when invoked from the tray.</summary>
   private async Task CheckUpdatesAsync()
   {
      if(_closed || _quitting || _updates is null || _updatePreferences is null)
      {
         return;
      }

      ShowPlayer();
      if(_updatePrompt is not null || DialogGuard.IsDialogOpen)
      {
         return;
      }

      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot, Activity);
      _updatePrompt = prompt;
      try
      {
         if(_pendingUpdate is { } update)
         {
            Activity.Info("Updates · Opened restart options for the verified download.");
            if(await prompt.ShowAsync(update.RestartAsync, prepared: true) && !_closed)
            {
               Quit();
            }
            return;
         }
         _startupCheck?.Cancel();
         Activity.Info("Updates · Opened manual check.");
         using var feed = new UpdateFeed();
         async Task<UpdateResult> RunAsync(Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken ct)
         {
            var service = new UpdateSession(_updates, feed, Activity, confirm, asset => LaunchUpdate(asset, restart: true));
            if((await service.CheckAsync(ct)).IsUpdateAvailable)
            {
               await service.DownloadAndApplyAsync(new Progress<int>(prompt.ReportDownload), ct);
            }
            return service.Outcome ?? UpdateResult.Unavailable;
         }

         if(await prompt.ShowAsync(RunAsync) && !_closed)
         {
            Quit();
         }
      }
      catch(System.Runtime.InteropServices.COMException) when(_closed || !AppWindow.IsVisible)
      {
         // The dispatcher lost its XAML root while the player was closing.
      }
      finally
      {
         Activity.Info("Updates · Closed update dialog.");
         _updatePrompt = null;
      }
   }



   /// <summary>Checking once leaves the startup preference unchanged.</summary>
   private async void OnAutomaticUpdates(object sender, RoutedEventArgs args)
   {
      if(_closed || _quitting || _updatePreferences is null || _updatePrompt is not null || DialogGuard.IsDialogOpen)
      {
         return;
      }

      _updateOptions = UpdatePrompt.Options(PlayerRoot, _settings.CheckForUpdatesOnStartup);
      try
      {
         ContentDialogResult? result = await DialogGuard.ShowAsync(_updateOptions);
         if(_closed || _quitting || result != ContentDialogResult.Primary)
         {
            return;
         }

         _startupCheck?.Cancel();
         _pendingUpdate = null;
         ShowUpdateNotice(null);
         bool saved = _updatePreferences.SetEnabled(!_settings.CheckForUpdatesOnStartup);
         if(saved)
         {
            Activity.Info(_settings.CheckForUpdatesOnStartup ? "Updates · Startup checks enabled." : "Updates · Startup checks disabled.");
         }
         else
         {
            await DialogGuard.ShowAsync(new ContentDialog
            {
               XamlRoot = PlayerRoot.XamlRoot,
               Title = "Couldn’t save update preferences",
               Content = "Automatic checks are off for this session. Check your settings folder and try again.",
               CloseButtonText = "Done",
            });
         }
      }
      catch(System.Runtime.InteropServices.COMException) when(_closed || !AppWindow.IsVisible)
      {
         // The player closed while Windows was dismissing the dialog.
      }
      finally
      {
         _updateOptions = null;
      }
   }



   /// <summary>Velopack waits for our normal settings save and audio shutdown before it replaces the player.</summary>
   private static void LaunchUpdate(VelopackAsset asset, bool restart)
   {
      IVelopackLocator locator = VelopackLocator.Current;
      var source = new SimpleFileSource(new DirectoryInfo(locator.PackagesDir!));
      var manager = new UpdateManager(source, locator: locator);
      manager.WaitExitThenApplyUpdates(asset, silent: !restart, restart: restart);
   }
}
