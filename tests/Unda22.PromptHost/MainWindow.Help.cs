/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using KofTwentyTwo.AppKit.Settings;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics.Imaging;


namespace Unda22;

public sealed partial class MainWindow
{
   private readonly PlayerSettings _settings = new();
   private readonly SettingsStore<PlayerSettings> _store;
   private static DeviceLog Activity { get; } = new();



   /// <summary>Use the linked menu with a local settings file and a browser that never leaves this process.</summary>
   private async Task CheckHelpAsync(string report)
   {
      var trace = new List<string>();
      ExplainPlayer();
      PlayerRoot.ActualThemeChanged += OnThemeChanged;
      ApplyPlayerTheme();
      Func<Task<bool>> response = () => Task.FromResult(true);
      MenuFlyout menu = SettingsMenu(OverlayBuild.Product.RepositoryUrl!, uri =>
      {
         trace.Add(uri.AbsoluteUri);
         return response();
      }, () => Task.CompletedTask, () => Task.CompletedTask);
      SettingsButton.Flyout = menu;
      await Command(menu, "Support");
      await Command(menu, "Issues");
      await Command(menu, "ReportIssue");
      await TogglePreferencesAsync(menu);
      trace.Add("saved");

      ((Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      ResizeOverlay(340, 360);
      await CheckGuideAsync(menu);
      trace.Add("guide");
      response = () => Task.FromResult(false);
      await CheckCopyLinkAsync(menu, "Support");
      response = () => throw new UnauthorizedAccessException();
      await CheckCopyLinkAsync(menu, "Issues");
      var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      response = () => pending.Task;
      Task link = Command(menu, "ReportIssue");
      await CheckUpdateOverlapAsync(link, pending);
      trace.Add("update owns dialog");

      pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      link = Command(menu, "Support");
      DismissHelp();
      pending.SetResult(false);
      await link.WaitAsync(TimeSpan.FromSeconds(2));
      if(_helpDialog is not null || DialogGuard.IsDialogOpen)
      {
         throw new InvalidOperationException("A late browser result reopened the dialog.");
      }
      trace.Add("released");
      PlayerRoot.ActualThemeChanged -= OnThemeChanged;
      File.WriteAllLines(report, trace);
   }



   private static Task Command(MenuFlyout menu, string id)
   {
      MenuFlyoutItem item = menu.Items.OfType<MenuFlyoutItem>().Single(entry =>
         string.Equals(AutomationProperties.GetAutomationId(entry), id, StringComparison.Ordinal));
      return ((IAsyncRelayCommand)item.Command).ExecuteAsync(null);
   }



   private async Task TogglePreferencesAsync(MenuFlyout menu)
   {
      foreach(string id in new[] { "ShowNotes", "ShowSplash" })
      {
         ToggleMenuFlyoutItem item = menu.Items.OfType<ToggleMenuFlyoutItem>().Single(entry =>
            string.Equals(AutomationProperties.GetAutomationId(entry), id, StringComparison.Ordinal));
         await ToggleAsync(item);
         if(item.IsChecked)
         {
            throw new InvalidOperationException($"{id} did not toggle.");
         }
      }
      foreach(string label in new[] { "Light", "48 kHz · Hi-Fi" })
      {
         RadioMenuFlyoutItem choice = menu.Items.OfType<MenuFlyoutSubItem>().SelectMany(group => group.Items)
            .OfType<RadioMenuFlyoutItem>().Single(option => string.Equals(option.Text, label, StringComparison.Ordinal));
         var peer = new MenuFlyoutItemAutomationPeer(choice);
         ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
         await Task.Delay(100);
      }
      PlayerSettings saved = _store.Load();
      if(saved.ShowNotes || saved.ShowSplashScreen || NotesPanel.Visibility != Visibility.Collapsed ||
         saved.ReferenceRate || saved.ThemeKind != AppTheme.Light || PlayerRoot.ActualTheme != ElementTheme.Light)
      {
         throw new InvalidOperationException("Missing persisted preferences or stale UI.");
      }

      static async Task ToggleAsync(ToggleMenuFlyoutItem item)
      {
         var peer = new ToggleMenuFlyoutItemAutomationPeer(item);
         ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
         await Task.Delay(100);
      }
   }



   /// <summary>Exercise the reverse ordering too. An open guide must prevent a network check.</summary>
   private async Task CheckGuideAsync(MenuFlyout menu)
   {
      Task guide = Command(menu, "Guide");
      await Task.Delay(500);
      if(!DialogGuard.IsDialogOpen || _helpDialog is not { Content: ScrollViewer { Content: StackPanel body } scroll } dialog ||
         dialog.ActualTheme != PlayerRoot.ActualTheme || body.Children.Count != 8 || scroll.ScrollableHeight <= 0 ||
         !body.Children.OfType<TextBlock>().Any(text => text.Text.Contains("listening time", StringComparison.Ordinal)))
      {
         throw new InvalidOperationException("Guide missing, incorrectly themed or not scrollable.");
      }
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, "guide-compact");
      bool attempted = false;
      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot);
      await prompt.ShowAsync((_, _) =>
      {
         attempted = true;
         prompt.Cancel();
         return Task.FromResult(UpdateResult.Deferred);
      });
      await ShowGuideAsync().WaitAsync(TimeSpan.FromSeconds(2));
      if(attempted || _helpDialog != dialog || !DialogGuard.IsDialogOpen)
      {
         throw new InvalidOperationException("Another command displaced the guide.");
      }
      scroll.ChangeView(null, scroll.ScrollableHeight, null, disableAnimation: true);
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
      while(Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) > 1)
      {
         await Task.Delay(16, timeout.Token);
      }
      if(body.Children.Last() is not TextBlock { IsTextTrimmed: false } last || !last.Text.Contains("Ctrl+Q", StringComparison.Ordinal)
         || last.TransformToVisual(scroll).TransformPoint(new Windows.Foundation.Point(0, last.ActualHeight)).Y > scroll.ActualHeight + 1)
      {
         throw new InvalidOperationException("The final listening guide paragraph was not reachable.");
      }
      using SoftwareBitmap end = await WindowFrame.ReadAsync(this);
      await SaveAsync(end, "guide-end");
      DismissHelp();
      await guide.WaitAsync(TimeSpan.FromSeconds(2));
   }



   private async Task CheckCopyLinkAsync(MenuFlyout menu, string id)
   {
      Task fallback = Command(menu, id);
      await Task.Delay(450);
      if(!DialogGuard.IsDialogOpen || _helpDialog?.Content is not TextBlock { IsTextSelectionEnabled: true } address)
      {
         throw new InvalidOperationException("A failed browser request must offer a selectable address.");
      }
      string expected = "https://git.kof22.com/KofTwentyTwo/Unda22" + (id is "Issues" ? "/issues" : "/src/branch/main/docs/Windows-player.md");
      if(!string.Equals(address.Text, expected, StringComparison.Ordinal) || address.IsTextTrimmed)
      {
         throw new InvalidOperationException("Incorrect or clipped browser fallback.");
      }
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, "link-" + id);
      DismissHelp();
      await fallback.WaitAsync(TimeSpan.FromSeconds(2));
   }



   private async Task CheckUpdateOverlapAsync(Task link, TaskCompletionSource<bool> pending)
   {
      Exception? failure = null;
      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot);
      await prompt.ShowAsync(async (_, token) =>
      {
         try
         {
            pending.SetResult(false);
            await link.WaitAsync(TimeSpan.FromSeconds(2), token);
            if(!DialogGuard.IsDialogOpen || _helpDialog is not null)
            {
               throw new InvalidOperationException("The manual update did not own the active dialog.");
            }
         }
         catch(Exception error)
         {
            failure = error;
         }
         finally
         {
            prompt.Cancel();
         }
         return UpdateResult.Deferred;
      });
      if(failure is not null || !link.IsCompletedSuccessfully || DialogGuard.IsDialogOpen)
      {
         throw new InvalidOperationException("The browser fallback conflicted with a manual update.", failure);
      }
   }
}
