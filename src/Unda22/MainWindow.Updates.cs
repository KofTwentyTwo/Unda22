/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;


namespace Unda22;

public sealed partial class MainWindow
{
   private InstalledUpdates? _updates;
   private UpdatePrompt? _updatePrompt;



   /// <summary>Discovery uses only local files and the Windows certificate cache.</summary>
   private async void DiscoverUpdates()
   {
      try
      {
         IVelopackLocator locator = VelopackLocator.Current;
         if(locator.IsPortable || locator.CurrentlyInstalledVersion is null)
         {
            return;
         }

         var local = new UpdateInstallation(locator.AppId, locator.Channel, locator.CurrentlyInstalledVersion.ToFullString(),
            Program.BuildVersion, locator.IsPortable, Environment.ProcessPath ?? "", locator.UpdateExePath ?? "", locator.PackagesDir ?? "");
         _updates = await Task.Run(() => InstalledUpdates.Open(local));
         if(!_closed && _updates is not null)
         {
            _updatesItem.Visibility = Visibility.Visible;
            _tray?.EnableUpdates(CheckUpdatesAsync);
         }
      }
      catch(Exception)
      {
         // Discovery is optional. An unreadable installation must still work offline.
      }
   }



   private async void OnUpdates(object sender, RoutedEventArgs args) => await CheckUpdatesAsync();



   /// <summary>A single shared dialog owns the listener's decision, including when invoked from the tray.</summary>
   private async Task CheckUpdatesAsync()
   {
      if(_closed || _updates is null)
      {
         return;
      }

      ShowPlayer();
      if(_updatePrompt is not null || KofTwentyTwo.AppKit.WinUI.DialogGuard.IsDialogOpen)
      {
         return;
      }

      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot);
      _updatePrompt = prompt;
      try
      {
         using var feed = new UpdateFeed();
         if(await prompt.ShowAsync((token, confirm, ct) => _updates.RunAsync(feed, token, confirm, LaunchUpdate, ct)) && !_closed)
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
         _updatePrompt = null;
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
