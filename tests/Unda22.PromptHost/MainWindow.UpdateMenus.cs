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
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Compare update commands in the settings and tray flyouts.</summary>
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
      VerifyOffer(pending, install, quit, false);
      await CheckMenuLayoutAsync(settings, "settings-compact");
      await CheckMenuLayoutAsync(tray, "tray-compact");
      ShowUpdateNotice(pending.Version);
      VerifyOffer(pending, install, quit, true);
      await CheckReadyMenusAsync(settings, tray);
      ShowUpdateNotice(null);
      VerifyOffer(pending, install, quit, false);
      ShowUpdateNotice(pending.Version);
      Task restart = ((IAsyncRelayCommand)install.Command).ExecuteAsync(null);
      if(restart.IsCompleted || _updatesItem.Command.CanExecute(null))
      {
         throw new InvalidOperationException("A second prompt could open during restart consent.");
      }
      later.SetResult(false);
      await restart;
      VerifyOffer(pending, install, quit, true);
   }



   /// <summary>Check both menus against the same offer state.</summary>
   private void VerifyOffer(PendingUpdate pending, MenuFlyoutItem install, MenuFlyoutItem quit, bool ready)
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



   /// <summary>Reopen the scrolled menus with a long version at normal and double text sizes.</summary>
   private async Task CheckReadyMenusAsync(MenuFlyout settings, MenuFlyout tray)
   {
      await CheckMenuLayoutAsync(settings, "settings-ready");
      await CheckMenuLayoutAsync(settings, "settings-ready-large", large: true);
      await CheckMenuLayoutAsync(tray, "tray-ready-large", large: true);
      await CheckMenuLayoutAsync(settings, "settings-large", large: true, tall: true);
   }



   /// <summary>Open the real menu templates at a private anchor, without registering a notification icon.</summary>
   private async Task CheckMenuLayoutAsync(MenuFlyout menu, string sample, bool large = false, bool tall = false)
   {
      ((Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      PlayerRoot.RequestedTheme = large ? ElementTheme.Light : ElementTheme.Dark;
      ResizeOverlay(tall ? 540 : 340, tall ? 720 : 360);
      await Task.Delay(160);
      menu.ShouldConstrainToRootBounds = true;
      menu.AreOpenCloseAnimationsEnabled = false;
      await SetFlyoutOpenAsync(SettingsButton, menu, true);
      DependencyObject parent = menu.Items[0];
      while(parent is not MenuFlyoutPresenter)
      {
         parent = VisualTreeHelper.GetParent(parent) ?? throw new InvalidOperationException("Menu presenter missing.");
      }
      var presenter = (MenuFlyoutPresenter)parent;
      TextBlock[] labels = large ? [.. Descendants(presenter).OfType<TextBlock>().Where(text => VisualTreeHelper.GetParent(text) is not FontIcon)] : [];
      foreach(TextBlock label in labels)
      {
         label.FontSize *= 2;
      }
      presenter.UpdateLayout();
      await Task.Delay(180);
      await CaptureMenuAsync(presenter, sample);
      if(presenter.ActualWidth > PlayerRoot.ActualWidth || presenter.ActualHeight > PlayerRoot.ActualHeight)
      {
         throw new InvalidOperationException($"{sample} exceeds the player at {presenter.ActualWidth} × {presenter.ActualHeight}.");
      }
      if(presenter.Background is not SolidColorBrush { Color.A: 255, Opacity: 1 })
      {
         throw new InvalidOperationException($"{sample} needs an opaque surface when the desktop backdrop is unavailable.");
      }
      if(presenter.ActualTheme != PlayerRoot.ActualTheme || !ReferenceEquals(menu.Items[0], FocusManager.GetFocusedElement(PlayerRoot.XamlRoot)))
      {
         throw new InvalidOperationException($"Incorrect theme or initial focus at {sample}.");
      }
      foreach(MenuFlyoutItemBase item in menu.Items.Where(i => i is not MenuFlyoutSeparator))
      {
         await CheckMenuItemAsync(item, presenter);
         if(item is MenuFlyoutItem action && ReferenceEquals(action.Command, _updatesItem.Command))
         {
            await CaptureMenuAsync(presenter, sample + "-update");
         }
      }
      await CaptureMenuAsync(presenter, sample + "-end");
      foreach(TextBlock label in labels)
      {
         label.FontSize /= 2;
      }
      presenter.UpdateLayout();
      await SetFlyoutOpenAsync(SettingsButton, menu, false);
      if(!ReferenceEquals(SettingsButton, FocusManager.GetFocusedElement(PlayerRoot.XamlRoot)))
      {
         throw new InvalidOperationException($"The anchor did not regain focus after dismissing {sample}.");
      }
   }



   /// <summary>Capture the flyout directly. Offscreen window capture can return a stale frame without the menu.</summary>
   private static async Task CaptureMenuAsync(MenuFlyoutPresenter presenter, string name)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 })
      {
         RenderTargetBitmap bitmap = await RenderMenuAsync(presenter);
         using var image = SoftwareBitmap.CreateCopyFromBuffer(await bitmap.GetPixelsAsync(),
            BitmapPixelFormat.Bgra8, bitmap.PixelWidth, bitmap.PixelHeight, BitmapAlphaMode.Premultiplied);
         await SaveAsync(image, name);
      }
   }



   /// <summary>Allow a freshly resized popup to reach the compositor. A detached or persistently invalid presenter still fails.</summary>
   private static async Task<RenderTargetBitmap> RenderMenuAsync(MenuFlyoutPresenter presenter)
   {
      for(int attempt = 0; ; attempt++)
      {
         var bitmap = new RenderTargetBitmap();
         try
         {
            await bitmap.RenderAsync(presenter);
            return bitmap;
         }
         catch(ArgumentException error) when(error.HResult == unchecked((int)0x80070057) && attempt < 3 &&
            presenter.IsLoaded && presenter.ActualWidth > 0 && presenter.ActualHeight > 0)
         {
            await Task.Delay(32);
            presenter.UpdateLayout();
         }
      }
   }



   /// <summary>The complete focused label must scroll into view and agree with the screen reader name.</summary>
   private static async Task CheckMenuItemAsync(MenuFlyoutItemBase item, MenuFlyoutPresenter presenter)
   {
      string name = FrameworkElementAutomationPeer.CreatePeerForElement(item).GetName();
      if(string.IsNullOrWhiteSpace(name) || !item.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException($"Menu command missing a name or keyboard focus: {AutomationProperties.GetAutomationId(item)}.");
      }
      TextBlock label = Descendants(item).OfType<TextBlock>().Single(text => string.Equals(text.Text, name, StringComparison.Ordinal));
      Rect bounds = default;
      for(int i = 0; i < 50; ++i)
      {
         await Task.Delay(16);
         bounds = label.TransformToVisual(presenter).TransformBounds(new Rect(0, 0, label.ActualWidth, label.ActualHeight));
         if(ReferenceEquals(FocusManager.GetFocusedElement(item.XamlRoot), item) && !label.IsTextTrimmed &&
            bounds.Width > 0 && bounds.Height > 0 && bounds.Left >= 0 && bounds.Top >= 0 && bounds.Height <= item.ActualHeight &&
            bounds.Right <= presenter.ActualWidth && bounds.Bottom <= presenter.ActualHeight)
         {
            return;
         }
      }
      throw new InvalidOperationException($"Menu label {name} missing or clipped at {bounds} in {presenter.ActualWidth} × {presenter.ActualHeight}.");
   }
}
