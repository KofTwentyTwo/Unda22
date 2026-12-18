/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

public sealed partial class MainWindow
{
   /// <summary>Exercise the actual flyouts without creating an Explorer icon or downloading a package.</summary>
   private async Task CheckUpdateMenusAsync(PendingUpdate pending)
   {
      MenuFlyout tray = _trayMenu!.Flyout;
      MenuFlyout settings = SettingsMenu(OverlayBuild.Product.RepositoryUrl!, _ => Task.FromResult(true),
         () => Task.CompletedTask, () => Task.CompletedTask);
      SettingsButton.Flyout = settings;
      if(tray.Items.Count != 4 || _updatesItem.Visibility != Visibility.Collapsed || _automaticItem.Visibility != Visibility.Collapsed)
      {
         throw new InvalidOperationException("Update commands appeared before installation verification.");
      }
      var later = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      EnableUpdateActions(() => pending.RestartAsync((_, _) => later.Task, default));
      var install = (MenuFlyoutItem)tray.Items[2];
      var quit = (MenuFlyoutItem)tray.Items[^1];
      if(tray.Items.Count != 5 || _updatesItem.Visibility != Visibility.Visible || _automaticItem.Visibility != Visibility.Visible ||
         !ReferenceEquals(install.Command, _updatesItem.Command) || !settings.Items.Contains(_updatesItem))
      {
         throw new InvalidOperationException("Expected a single shared update command in the two menus.");
      }
      Verify(false);
      ShowUpdateNotice(pending.Version);
      Verify(true);
      ShowUpdateNotice(null);
      Verify(false);
      ShowUpdateNotice(pending.Version);
      Task restart = ((IAsyncRelayCommand)install.Command).ExecuteAsync(null);
      if(restart.IsCompleted || _updatesItem.Command.CanExecute(null))
      {
         throw new InvalidOperationException("A second prompt could open during restart consent.");
      }
      later.SetResult(false);
      await restart;
      Verify(true);

      void Verify(bool ready)
      {
         string label = ready ? $"Install {pending.Version} now…" : "Check for updates…";
         string exit = ready ? "Quit Unda22 Nightly and update" : "Quit Unda22 Nightly";
         string button = ready ? "Quit and update Unda22" : "Quit Unda22";
         if(!install.Command.CanExecute(null) || !string.Equals(install.Text, label, StringComparison.Ordinal) ||
            !string.Equals(_updatesItem.Text, label, StringComparison.Ordinal) ||
            !string.Equals(quit.Text, exit, StringComparison.Ordinal) ||
            !string.Equals(AutomationProperties.GetName(QuitButton), button, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Expected {label} and {exit}. Found {install.Text} and {quit.Text}.");
         }
         foreach(Button action in new[] { SettingsButton, QuitButton })
         {
            string help = AutomationProperties.GetHelpText(action);
            if(help.Contains(pending.Version, StringComparison.Ordinal) != ready ||
               (action == QuitButton && help.Contains("without restarting", StringComparison.Ordinal) != ready) ||
               ToolTipService.GetToolTip(action) is not ToolTip { Content: TextBlock text } ||
               !string.Equals(help, text.Text, StringComparison.Ordinal))
            {
               throw new InvalidOperationException("The update tooltip and accessible help must agree with the menu.");
            }
         }
      }
   }
}
