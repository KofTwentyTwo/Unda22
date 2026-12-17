/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Secrets;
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
            Program.BuildVersion, locator.IsPortable, Environment.ProcessPath ?? "", locator.UpdateExePath ?? "", locator.PackagesDir ?? "");
         _updates = await Task.Run(() => InstalledUpdates.Open(local));
         if(!_closed && _updates is not null)
         {
            Activity.Info("Updates · Installed application verified. Update controls enabled.");
            _updatePreferences = new UpdatePreferences(_settings, new CredentialManagerVault(Program.Product.Id), () => _store.Save(_settings));
            _updatesItem.Visibility = _automaticItem.Visibility = Visibility.Visible;
            _tray?.EnableUpdates(CheckUpdatesAsync);
            await CheckQuietlyAsync(_updatePreferences);
         }
      }
      catch(Exception)
      {
         Activity.Warning("Updates · Local discovery or startup check unavailable. Playback remains offline.");
      }
   }



   /// <summary>Advertise a newer version without activating the player or opening a dialog.</summary>
   private async Task CheckQuietlyAsync(UpdatePreferences access)
   {
      using var cancellation = new CancellationTokenSource();
      _startupCheck = cancellation;
      try
      {
         using var feed = new UpdateFeed();
         Activity.Info(_settings.CheckForUpdatesOnStartup ? "Updates · Evaluating startup check." : "Updates · Automatic checks disabled.");
         string? version = await access.CheckAtStartupAsync(_updates, feed, cancellation.Token);
         if(!_closed && !cancellation.IsCancellationRequested && version is not null)
         {
            Activity.Info("Updates · New version available for review.");
            ShowUpdateNotice(version);
         }
      }
      finally
      {
         _startupCheck = null;
      }
   }



   private void ShowUpdateNotice(string? version)
   {
      _updatesItem.Text = version is null ? "Check for updates…" : $"Review update to {version}…";
      Gear.Glyph = version is null ? "\uE713" : "\uE896";
      AutomationProperties.SetName(SettingsButton, version is null ? "Settings" : "Settings, update available");
      Explain(SettingsButton, version is null ? "Personalize the player, read the listening guide or get help." :
         $"Unda22 {version} is available. Review the update in Settings.");
   }



   private async void OnUpdates(object sender, RoutedEventArgs args) => await CheckUpdatesAsync();



   /// <summary>A single shared dialog owns the listener's decision, including when invoked from the tray.</summary>
   private async Task CheckUpdatesAsync()
   {
      if(_closed || _updates is null || _updatePreferences is null)
      {
         return;
      }

      ShowPlayer();
      if(_updatePrompt is not null || DialogGuard.IsDialogOpen)
      {
         return;
      }

      _startupCheck?.Cancel();
      ShowUpdateNotice(null);
      Activity.Info("Updates · Opened manual check.");
      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot);
      _updatePrompt = prompt;
      try
      {
         using var feed = new UpdateFeed();
         async Task<UpdateResult> RunAsync(string token, Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken ct)
         {
            var service = new UpdateSession(_updates, feed, token, confirm, LaunchUpdate);
            if((await service.CheckAsync(ct)).IsUpdateAvailable)
            {
               await service.DownloadAndApplyAsync(new Progress<int>(prompt.ReportDownload), ct);
            }
            UpdateResult outcome = service.Outcome ?? throw new InvalidDataException("Update unavailable.");
            Activity.Info($"Updates · Manual check finished. {outcome}.");
            return outcome;
         }

         if(await prompt.ShowAsync(RunAsync, _updatePreferences.SavedToken()) && !_closed)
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
         Activity.Info("Updates · Closed manual check.");
         _updatePrompt = null;
      }
   }



   /// <summary>Saving credentials is a separate choice from a one-time update check.</summary>
   private async void OnAutomaticUpdates(object sender, RoutedEventArgs args)
   {
      if(_closed || _updatePreferences is null || _updatePrompt is not null || DialogGuard.IsDialogOpen)
      {
         return;
      }

      PasswordBox input = UpdatePrompt.TokenInput();
      _updateOptions = UpdatePrompt.Options(PlayerRoot, input, _updatePreferences.SavedToken() is not null);
      try
      {
         ContentDialogResult? result = await DialogGuard.ShowAsync(_updateOptions);
         if(_closed || result is not (ContentDialogResult.Primary or ContentDialogResult.Secondary))
         {
            return;
         }

         _startupCheck?.Cancel();
         ShowUpdateNotice(null);
         bool saved = result == ContentDialogResult.Primary ? _updatePreferences.Enable(input.Password) : _updatePreferences.Forget();
         input.Password = "";
         Activity.Info(saved ? "Updates · Saved preferences." : "Updates · Could not save preferences.");
         if(!saved)
         {
            await DialogGuard.ShowAsync(new ContentDialog
            {
               XamlRoot = PlayerRoot.XamlRoot,
               Title = "Couldn’t save update preferences",
               Content = "Automatic checks are off for this session. Check Windows Credential Manager and try again.",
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
         input.Password = "";
         _updateOptions = null;
      }
   }



   /// <summary>Velopack waits for our normal settings save and audio shutdown before it replaces the player.</summary>
   private static void LaunchUpdate(VelopackAsset asset)
   {
      IVelopackLocator locator = VelopackLocator.Current;
      var source = new SimpleFileSource(new DirectoryInfo(locator.PackagesDir!));
      var manager = new UpdateManager(source, locator: locator);
      manager.WaitExitThenApplyUpdates(asset, silent: false, restart: true);
   }
}
