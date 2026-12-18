/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;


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
      await CheckSettingsLayoutAsync(settings, large: false);
      ShowUpdateNotice(pending.Version);
      Verify(true);
      await CheckSettingsLayoutAsync(settings, large: true);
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



   /// <summary>Keep the native popup inside an offscreen work area while checking the real menu templates.</summary>
   private async Task CheckSettingsLayoutAsync(MenuFlyout menu, bool large)
   {
      ((Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      PlayerRoot.RequestedTheme = large ? ElementTheme.Light : ElementTheme.Dark;
      ResizeOverlay(large ? 540 : 340, large ? 720 : 360);
      await Task.Delay(160);
      menu.ShouldConstrainToRootBounds = true;
      menu.AreOpenCloseAnimationsEnabled = false;
      await SetFlyoutOpenAsync(SettingsButton, menu, true);
      DependencyObject parent = _updatesItem;
      while(parent is not MenuFlyoutPresenter)
      {
         parent = VisualTreeHelper.GetParent(parent) ?? throw new InvalidOperationException("Settings menu presenter missing.");
      }
      var presenter = (MenuFlyoutPresenter)parent;
      if(large)
      {
         foreach(TextBlock text in Descendants(presenter).OfType<TextBlock>())
         {
            if(VisualTreeHelper.GetParent(text) is not FontIcon)
            {
               text.FontSize *= 2;
            }
         }
         presenter.UpdateLayout();
      }
      await Task.Delay(180);
      string size = large ? "large" : "compact";
      await CaptureFlyoutAsync("settings-" + size);
      if(presenter.Background is not SolidColorBrush { Color.A: 255, Opacity: 1 })
      {
         throw new InvalidOperationException("Settings needs an opaque surface when the desktop backdrop is unavailable.");
      }
      if(presenter.ActualTheme != PlayerRoot.ActualTheme || !ReferenceEquals(menu.Items[0], FocusManager.GetFocusedElement(PlayerRoot.XamlRoot)))
      {
         throw new InvalidOperationException($"Incorrect theme or initial Settings focus at {size}.");
      }
      foreach(MenuFlyoutItemBase item in menu.Items.Where(i => i is not MenuFlyoutSeparator))
      {
         await CheckSettingsItemAsync(item, presenter);
      }
      await CaptureFlyoutAsync("settings-" + size + "-end");
      await SetFlyoutOpenAsync(SettingsButton, menu, false);
      if(!ReferenceEquals(SettingsButton, FocusManager.GetFocusedElement(PlayerRoot.XamlRoot)))
      {
         throw new InvalidOperationException("Settings did not regain focus after dismissal.");
      }
   }



   /// <summary>The complete focused label must scroll into view and agree with the screen reader name.</summary>
   private static async Task CheckSettingsItemAsync(MenuFlyoutItemBase item, MenuFlyoutPresenter presenter)
   {
      string name = FrameworkElementAutomationPeer.CreatePeerForElement(item).GetName();
      if(string.IsNullOrWhiteSpace(name) || !item.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException($"Settings command missing a name or keyboard focus: {AutomationProperties.GetAutomationId(item)}.");
      }
      TextBlock label = Descendants(item).OfType<TextBlock>().Single(text => string.Equals(text.Text, name, StringComparison.Ordinal));
      Rect bounds = default;
      for(int i = 0; i < 50; ++i)
      {
         await Task.Delay(16);
         bounds = label.TransformToVisual(presenter).TransformBounds(new Rect(0, 0, label.ActualWidth, label.ActualHeight));
         if(ReferenceEquals(FocusManager.GetFocusedElement(item.XamlRoot), item) && !label.IsTextTrimmed &&
            bounds.Width > 0 && bounds.Height > 0 && bounds.Left >= 0 && bounds.Top >= 0 &&
            bounds.Right <= presenter.ActualWidth && bounds.Bottom <= presenter.ActualHeight)
         {
            return;
         }
      }
      throw new InvalidOperationException($"Settings label {name} missing or clipped at {bounds} in {presenter.ActualWidth} × {presenter.ActualHeight}.");
   }
}
