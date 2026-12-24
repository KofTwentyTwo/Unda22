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
using Microsoft.UI.Xaml.Input;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Verify guidance through the same controls used by listeners.</summary>
public sealed partial class MainWindow
{
   /// <summary>Isolate test preferences from the installed player.</summary>
   private readonly PlayerSettings _settings = new();



   /// <summary>Read persisted preferences back from the fixture.</summary>
   private readonly SettingsStore<PlayerSettings> _store;



   /// <summary>Collect help events in the isolated activity log.</summary>
   private static TestActivityLog Activity { get; } = new();



   /// <summary>Check the tooltip and accessible help after changing the same command in both windows.</summary>
   private void CheckDirectionHelp(MiniPlayer mini)
   {
      PlaybackInfo original = _sample.Snapshot;
      (Button trayStay, Button trayMove) = mini.Directions;
      double height = trayStay.ActualHeight;
      Check(PlaybackState.Paused, 0, PhraseRequest.None, "Play", "Play");
      Check(PlaybackState.Playing, 0, PhraseRequest.None, "echo", "two to four seconds");
      Check(PlaybackState.Playing, 0, PhraseRequest.Hold, "Cancel", "bass");
      Check(PlaybackState.Paused, 0, PhraseRequest.Hold, "buffer", "Play");
      Check(PlaybackState.Playing, 1, PhraseRequest.None, "build", "bass");
      Check(PlaybackState.Playing, 1, PhraseRequest.Flow, "release", "bass");
      Check(PlaybackState.Paused, 1, PhraseRequest.Flow, "buffer", "Play");
      Check(PlaybackState.Playing, 1, PhraseRequest.Move, "queued", "queued");
      Check(PlaybackState.Paused, 1, PhraseRequest.Move, "Play", "Play");
      _sample.Snapshot = original with { State = PlaybackState.Lost, Active = 0, DeviceError = unchecked((int)0x8889000A) };
      Model.Refresh();
      trayStay.UpdateLayout();
      TextBlock status = Descendants(mini.Content).OfType<TextBlock>().Single(text => AutomationProperties.GetAutomationId(text) is "MiniStatus");
      if(status.IsTextTrimmed || !status.Text.Contains("Output busy", StringComparison.Ordinal) ||
         !string.Equals(status.Text, AutomationProperties.GetName(Feedback), StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The mini player must show the same recovery action as the player.");
      }
      _sample.Snapshot = original;
      Model.Refresh();

      //////////////////////////////////////////////////////////
      // Compare transport guidance with the simulated state. //
      //////////////////////////////////////////////////////////
      void Check(PlaybackState state, uint held, PhraseRequest request, string holdHint, string moveHint)
      {
         _sample.Snapshot = _sample.Snapshot with { State = state, Held = held, Pending = request };
         Model.Refresh();
         trayStay.UpdateLayout();
         if(Math.Abs(trayStay.ActualHeight - height) > 1 || Math.Abs(trayMove.ActualHeight - height) > 1)
         {
            throw new InvalidOperationException($"Tray action heights changed from {height} to {trayStay.ActualHeight} and {trayMove.ActualHeight} for {Model.HoldLabel} and {Model.MoveLabel}.");
         }
         Verify(StayButton, holdHint);
         Verify(trayStay, holdHint);
         Verify(MoveButton, moveHint);
         Verify(trayMove, moveHint);
      }

      ////////////////////////////////////////////////////////////////////
      // Verify the selected help scenario against its expected output. //
      ////////////////////////////////////////////////////////////////////
      static void Verify(Button button, string hint)
      {
         AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(button);
         if(!Descendants(button).OfType<TextBlock>().Any(text => text.Opacity > 0 && !text.IsTextTrimmed &&
            string.Equals(text.Text, peer.GetName(), StringComparison.Ordinal)))
         {
            throw new InvalidOperationException($"Missing or clipped direction label '{peer.GetName()}'.");
         }
         if(ToolTipService.GetToolTip(button) is not ToolTip { Content: TextBlock { TextWrapping: TextWrapping.Wrap } tip } ||
            !tip.Text.Contains(hint, StringComparison.Ordinal) || !string.Equals(peer.GetHelpText(), tip.Text, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Expected {peer.GetName()} help about {hint}. Found '{peer.GetHelpText()}'.");
         }
      }
   }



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
      LogWindow log = ShowActivityLog(OverlayBuild.Product);
      try
      {
         await CheckLogThemeAsync(log, ElementTheme.Dark);
         await TogglePreferencesAsync(menu);
         await CheckLogThemeAsync(log, ElementTheme.Light);
      }
      finally
      {
         log.Close();
      }
      trace.Add("saved");

      await CheckCompactGuidesAsync(menu);
      trace.Add("guide");
      response = () => Task.FromResult(false);
      await CheckCopyLinkAsync(menu, "Support");
      response = () => throw new UnauthorizedAccessException();
      await CheckCopyLinkAsync(menu, "Issues");
      var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      response = () => pending.Task;
      Task link = Command(menu, "ReportIssue");
      await VerifyPromptReleaseAsync(await CheckUpdateOverlapAsync(link, pending));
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



   /// <summary>Drain finalizers in the isolated host while the XAML dispatcher can still process releases.</summary>
   private static async Task VerifyPromptReleaseAsync(WeakReference<UpdatePrompt> dismissed)
   {
      await Task.Yield();
      await Task.Run(() =>
      {
         GC.Collect();
         GC.WaitForPendingFinalizers();
      }).WaitAsync(TimeSpan.FromSeconds(5));
      if(dismissed.TryGetTarget(out _))
      {
         throw new InvalidOperationException("The dismissed prompt still owns its dialog.");
      }
   }



   /// <summary>Use the actual AppKit viewer with a blank test log. Never capture real device or account details.</summary>
   private async Task CheckLogThemeAsync(LogWindow log, ElementTheme theme)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
      while(log.Content is not Panel { IsLoaded: true } root || root.ActualTheme != theme ||
         root.Background is not Microsoft.UI.Xaml.Media.SolidColorBrush background ||
         PlayerRoot.Background is not Microsoft.UI.Xaml.Media.SolidColorBrush player || background.Color != player.Color)
      {
         await Task.Delay(16, timeout.Token);
      }
      // Allow the selected Follow button's background transition to finish.
      await Task.Delay(320);
      var bitmap = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
      await bitmap.RenderAsync(log.Content);
      await CaptureAsync(bitmap, $"log-{theme}");
   }



   /// <summary>Locate a particular menu action without relying on item order.</summary>
   private static Task Command(MenuFlyout menu, string id)
   {
      MenuFlyoutItem item = menu.Items.OfType<MenuFlyoutItem>().Single(entry =>
         string.Equals(AutomationProperties.GetAutomationId(entry), id, StringComparison.Ordinal));
      return ((IAsyncRelayCommand)item.Command).ExecuteAsync(null);
   }



   /// <summary>Use a file that permits reading but rejects atomic replacement.</summary>
   private async Task CheckSaveRecoveryAsync(string report)
   {
      MenuFlyout menu = SettingsMenu(OverlayBuild.Product.RepositoryUrl!, _ => Task.FromResult(true),
         () => Task.CompletedTask, () => Task.CompletedTask);
      SettingsButton.Flyout = menu;
      await TogglePreferencesAsync(menu);
      byte[] original = File.ReadAllBytes(_store.Path);
      Activity.Lines.Clear();
      Activity.Warnings.Clear();
      Model.Volume = 37;
      using(File.Open(_store.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
      {
         await SelectAsync(menu, "96 kHz · Reference");
         SavePreferences();
         if(!_settings.ReferenceRate || !original.SequenceEqual(File.ReadAllBytes(_store.Path)) ||
            Activity.Warnings.Count != 1 || Activity.Lines.Count != 1)
         {
            throw new InvalidOperationException("A rejected write must warn once and keep the previous file.");
         }
      }
      SavePreferences();
      SavePreferences();
      PlayerSettings saved = _store.Load();
      if(!saved.ReferenceRate || saved.Volume != 37 || saved.ShowNotes || saved.ShowSplashScreen || Activity.Lines.Count != 2 ||
         !Activity.Lines.Last().Contains("Next session will use 96 kHz", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("Expected a single rate confirmation after recovery.");
      }

      UpdatePreferences updates = CreateUpdatePreferences();
      foreach(bool previous in new[] { false, true })
      {
         if(!updates.SetEnabled(previous))
         {
            throw new InvalidOperationException("Could not save the initial startup preference.");
         }
         using(File.Open(_store.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
         {
            Activity.Warnings.Clear();
            if(updates.SetEnabled(!previous) || _settings.CheckForUpdatesOnStartup || _store.Load().CheckForUpdatesOnStartup != previous ||
               !Activity.Warnings.Single().Contains("Checks are off for this session", StringComparison.Ordinal))
            {
               throw new InvalidOperationException("Failed changes must leave startup checks off and warn the listener.");
            }
         }
      }
      SavePreferences();
      if(_store.Load().CheckForUpdatesOnStartup)
      {
         throw new InvalidOperationException("Recovery did not persist the opt-out.");
      }
      File.WriteAllLines(report, ["rate recovered", "consent recovered"]);
   }



   /// <summary>Invoke the real menu action and wait until its settings handler has run.</summary>
   private static async Task SelectAsync(MenuFlyout menu, string label)
   {
      RadioMenuFlyoutItem choice = menu.Items.Concat(menu.Items.OfType<MenuFlyoutSubItem>().SelectMany(group => group.Items))
         .OfType<RadioMenuFlyoutItem>().Single(option => string.Equals(option.Text, label, StringComparison.Ordinal));
      var peer = new MenuFlyoutItemAutomationPeer(choice);
      await ClickAsync(choice, ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke);
   }



   /// <summary>Wait for the dispatched click to finish on the UI thread.</summary>
   private static async Task ClickAsync(MenuFlyoutItem item, Action invoke)
   {
      var clicked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      item.Click += OnClick;
      try
      {
         invoke();
         await clicked.Task.WaitAsync(TimeSpan.FromSeconds(3));
      }
      finally
      {
         item.Click -= OnClick;
      }

      ////////////////////////////////////////////////////////////////
      // Complete the wait only after the control raises its click. //
      ////////////////////////////////////////////////////////////////
      void OnClick(object sender, RoutedEventArgs args) => clicked.TrySetResult();
   }



   /// <summary>Confirm the real toggles, theme and source rate reach the isolated file.</summary>
   private async Task TogglePreferencesAsync(MenuFlyout menu)
   {
      ToggleMenuFlyoutItem focus = menu.Items.OfType<ToggleMenuFlyoutItem>().Single(entry =>
         string.Equals(AutomationProperties.GetAutomationId(entry), "DeepFocus", StringComparison.Ordinal));
      _sample.Snapshot = _sample.Snapshot with { Mode = PhraseRequest.ModeFlow };
      await ToggleAsync(focus);
      if(!focus.IsChecked || !string.Equals(Flow.Text, "FLOW → DEEP FOCUS", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The mode label did not show the queued selection.");
      }
      ToggleMenuFlyoutItem less = menu.Items.OfType<ToggleMenuFlyoutItem>().Single(entry =>
         string.Equals(AutomationProperties.GetAutomationId(entry), "LessMelody", StringComparison.Ordinal));
      await ToggleAsync(less);
      if(focus.IsChecked || !less.IsChecked || !string.Equals(Flow.Text, "FLOW → LESS MELODY", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The replacement mode did not supersede Deep Focus.");
      }
      await ToggleAsync(less);
      if(less.IsChecked || !string.Equals(Flow.Text, "FLOW", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("Cancelling a pending mode did not restore Flow.");
      }
      var modes = (MenuFlyout)ModeButton.Flyout;
      await SelectAsync(modes, "Deep Focus");
      if(Model.SelectedMode != PhraseRequest.ModeDeepFocus || !string.Equals(Flow.Text, "FLOW → DEEP FOCUS", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The header must queue a mode without replacing the current one.");
      }
      await SelectAsync(modes, "Flow");
      if(!string.Equals(Flow.Text, "FLOW", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The header must allow returning to Flow.");
      }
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
      await SelectAsync(menu, "Light");
      await SelectAsync(menu, "48 kHz · Hi-Fi");
      PlayerSettings saved = _store.Load();
      if(saved.ShowNotes || saved.ShowSplashScreen || NotesPanel.Visibility != Visibility.Collapsed ||
         saved.ReferenceRate || saved.ThemeKind != AppTheme.Light || PlayerRoot.ActualTheme != ElementTheme.Light)
      {
         throw new InvalidOperationException("Missing persisted preferences or stale UI.");
      }

      ////////////////////////////////////////////////////////////////////
      // Drive the real automation peer and wait for the click handler. //
      ////////////////////////////////////////////////////////////////////
      static async Task ToggleAsync(ToggleMenuFlyoutItem item)
      {
         var peer = new ToggleMenuFlyoutItemAutomationPeer(item);
         await ClickAsync(item, ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle);
      }
   }



   /// <summary>A compact player hides the notes panel. Keep the guide available unless the listener opted out.</summary>
   private async Task CheckCompactGuidesAsync(MenuFlyout menu)
   {
      ((Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      ResizeOverlay(340, 360);
      await CheckToolTipsAsync();
      await CheckGuideAsync(menu);
      _settings.ShowNotes = true;
      _sample.Snapshot = Cue(112, 0) with { CurrentMusic = 0x41152a5c, UpcomingMusic = 0x41552a23 };
      Model.Refresh();
      await CheckGuideAsync(menu);
   }



   /// <summary>Measure the real popups in the compact player without taking over the desktop pointer.</summary>
   private async Task CheckToolTipsAsync()
   {
      foreach(FrameworkElement label in new FrameworkElement[] { Heading, ModeButton, Tempo, KeyLabel, ElapsedTime, QualityLabel })
      {
         var popup = (ToolTip)ToolTipService.GetToolTip(label);
         var content = (TextBlock)popup.Content;
         double fontSize = content.FontSize;
         popup.PlacementTarget = label;
         popup.IsOpen = true;
         try
         {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            while(!content.IsLoaded || content.ActualHeight <= 0)
            {
               await Task.Delay(16, timeout.Token);
            }
            double previousHeight = 0;
            foreach(int scale in new[] { 1, 2 })
            {
               content.FontSize = fontSize * scale;
               popup.UpdateLayout();
               if(!popup.IsOpen || content.IsTextTrimmed || content.ActualWidth <= 0 || content.ActualHeight <= previousHeight ||
                  content.ActualWidth > popup.ActualWidth + 1 || content.ActualHeight > popup.ActualHeight + 1 ||
                  popup.ActualWidth > PlayerRoot.ActualWidth + 1 || popup.ActualHeight > PlayerRoot.ActualHeight + 1)
               {
                  throw new InvalidOperationException($"{label.Name} at {scale}x has {content.ActualWidth} × {content.ActualHeight} text in a {popup.ActualWidth} × {popup.ActualHeight} tip.");
               }
               previousHeight = content.ActualHeight;
            }
         }
         finally
         {
            popup.IsOpen = false;
            content.FontSize = fontSize;
         }
      }
   }



   /// <summary>Exercise the reverse ordering too. An open guide must prevent a network check.</summary>
   private async Task CheckGuideAsync(MenuFlyout menu)
   {
      Task guide = Command(menu, "Guide");
      await Task.Delay(500);
      if(!DialogGuard.IsDialogOpen || _helpDialog is not { Content: ScrollViewer { Content: StackPanel body } scroll } dialog ||
         dialog.ActualTheme != PlayerRoot.ActualTheme || scroll.ScrollableHeight <= 0 || scroll.VerticalOffset > 1 ||
         !body.Children.OfType<TextBlock>().Any(text => text.Text.Contains("listening time", StringComparison.Ordinal)))
      {
         throw new InvalidOperationException("Guide missing, incorrectly themed or not scrollable.");
      }
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      string prefix = ShowNotes ? "guide-notes" : "guide";
      await SaveAsync(image, prefix + "-compact");
      CheckGuideHelp(body);
      CheckPassage(body);
      CheckOutputHelp(body);
      bool attempted = false;
      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot, Activity);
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
      await CheckReadingScrollAsync(scroll, body, prefix + "-end", "Ctrl+Q");
      double originalHeight = scroll.ScrollableHeight;
      foreach(TextBlock text in body.Children.OfType<TextBlock>())
      {
         text.FontSize *= 2;
      }
      dialog.UpdateLayout();
      if(scroll.ScrollableHeight <= originalHeight)
      {
         throw new InvalidOperationException("Doubling the text did not reflow the guide.");
      }
      await CheckReadingScrollAsync(scroll, body, prefix + "-large-end", "Ctrl+Q");
      CloseGuide(dialog);
      await guide.WaitAsync(TimeSpan.FromSeconds(2));
   }



   /// <summary>The guide holds the passage the listener opened, even as the underlying tooltip changes.</summary>
   private void CheckPassage(StackPanel body)
   {
      TextBlock? detail = body.Children.OfType<TextBlock>().SingleOrDefault(text =>
         string.Equals(AutomationProperties.GetAutomationId(text), "GuideNotes", StringComparison.Ordinal));
      if(!ShowNotes)
      {
         if(detail is not null || body.Children.OfType<TextBlock>().Any(text => text.Text is "DJ notes"))
         {
            throw new InvalidOperationException("The guide ignored the DJ notes preference.");
         }
         return;
      }
      if(body.Children[0] is not TextBlock { Text: "DJ notes" } || detail is null || !ReferenceEquals(body.Children[1], detail) ||
         ToolTipService.GetToolTip(NotesPanel) is not ToolTip { Content: TextBlock tip } ||
         !string.Equals(detail.Text, tip.Text, StringComparison.Ordinal) || !string.Equals(tip.Text, Model.Notes.Detail, StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The guide must start with the current DJ note from the player.");
      }
      string original = detail.Text;
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(detail);
      if(!peer.GetName().Contains("A, C sharp, E", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The guide must spell out the pitches for a screen reader.");
      }
      _sample.Snapshot = Cue(120, 0) with { Held = 1 };
      Model.Refresh();
      if(!string.Equals(detail.Text, original, StringComparison.Ordinal) || string.Equals(tip.Text, original, StringComparison.Ordinal))
      {
         throw new InvalidOperationException("A new phrase must update the player and leave the open guide still.");
      }
   }



   /// <summary>Change the route while the guide is open. The music passage stays still, but output advice must stay current.</summary>
   private void CheckOutputHelp(StackPanel body)
   {
      PlaybackInfo original = _sample.Snapshot;
      Check(original with { SourceRate = 96000, MixRate = 44100, State = PlaybackState.Playing }, "44.1 kHz");
      Check(original with { SourceRate = 96000, MixRate = 96000, State = PlaybackState.Playing }, "matches");
      _sample.Snapshot = original with { State = PlaybackState.Lost, Active = 0 };
      Model.Refresh();
      body.UpdateLayout();
      if(QualityLabel.Visibility != Visibility.Collapsed || OutputAdvice.Visibility != Visibility.Visible ||
         FrameworkElementAutomationPeer.CreatePeerForElement(OutputAdvice)?.GetName() is not PlayerViewModel.OutputAdvice ||
         !body.Children.OfType<TextBlock>().Any(text => text.Text is PlayerViewModel.OutputAdvice))
      {
         throw new InvalidOperationException("The guide and output row must replace the previous rate with the recovery action.");
      }
      _sample.Snapshot = _sample.Snapshot with { DeviceError = unchecked((int)0x88890008) };
      Model.Refresh();
      body.UpdateLayout();
      string detail = AutomationProperties.GetHelpText(OutputAdvice);
      if(!detail.Contains("Windows Sound settings", StringComparison.Ordinal) ||
         !body.Children.OfType<TextBlock>().Any(text => string.Equals(text.Text, detail, StringComparison.Ordinal)) ||
         ToolTipService.GetToolTip(OutputAdvice) is not ToolTip { Content: TextBlock tip } ||
         !string.Equals(tip.Text, detail, StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The guide, tooltip and accessible help must follow a changed output failure.");
      }
      _sample.Snapshot = original;
      Model.Refresh();
      body.UpdateLayout();
      CheckGuideHelp(body);

      //////////////////////////////////////////////////////////////////////
      // Compare the player guidance with the supplied playback snapshot. //
      //////////////////////////////////////////////////////////////////////
      void Check(PlaybackInfo info, string expected)
      {
         _sample.Snapshot = info;
         Model.Refresh();
         body.UpdateLayout();
         CheckGuideHelp(body);
         if(!AutomationProperties.GetHelpText(QualityLabel).Contains(expected, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Expected current output help about {expected}.");
         }
      }
   }



   /// <summary>Verify the last tab stop accepts keyboard focus and dismisses the guide.</summary>
   private static void CloseGuide(ContentDialog dialog)
   {
      if(FocusManager.FindLastFocusableElement(dialog) is not Button { Content: "Done" } close || !close.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException("Done must accept keyboard focus at the end of the guide.");
      }
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(close);
      ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
   }



   /// <summary>Check that pointer, assistive technology and guide readers get the same explanations.</summary>
   private void CheckGuideHelp(StackPanel body)
   {
      if(FrameworkElementAutomationPeer.CreatePeerForElement(Tempo).GetName() is not "120 beats per minute" ||
         FrameworkElementAutomationPeer.CreatePeerForElement(KeyLabel).GetName() is not "F sharp minor")
      {
         throw new InvalidOperationException("The accessible tempo and key must spell out BPM and the sharp sign.");
      }
      FrameworkElement[] labels = [Heading, ModeButton, Tempo, KeyLabel, ElapsedTime, QualityLabel];
      foreach(FrameworkElement element in labels)
      {
         AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(element);
         if(ToolTipService.GetToolTip(element) is not ToolTip { Content: TextBlock { TextWrapping: TextWrapping.Wrap } tip } ||
            string.IsNullOrWhiteSpace(tip.Text) || !string.Equals(peer.GetHelpText(), tip.Text, StringComparison.Ordinal) ||
            !body.Children.OfType<TextBlock>().Any(text => string.Equals(text.Text, tip.Text, StringComparison.Ordinal)))
         {
            throw new InvalidOperationException($"The guide and contextual help disagree for {element.Name}.");
         }
      }
   }



   /// <summary>Require initial focus, a named scroll pattern and a reachable final line at both text sizes.</summary>
   private async Task CheckReadingScrollAsync(ScrollViewer scroll, StackPanel body, string capture, string finalText)
   {
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(scroll);
      if(!ReferenceEquals(FocusManager.GetFocusedElement(scroll.XamlRoot), scroll) || !scroll.IsTabStop ||
         !scroll.UseSystemFocusVisuals || string.IsNullOrWhiteSpace(peer.GetName()) || string.IsNullOrWhiteSpace(peer.GetHelpText()) ||
         peer.GetPattern(PatternInterface.Scroll) is not IScrollProvider { VerticallyScrollable: true, HorizontallyScrollable: false } provider)
      {
         throw new InvalidOperationException($"Check reading area focus, name and scrolling. Focus {scroll.FocusState}, name {peer.GetName()}.");
      }
      if(body.Children.OfType<TextBlock>().Any(text => text.IsTextTrimmed || text.TextWrapping != TextWrapping.Wrap ||
         text.ActualWidth > scroll.ActualWidth || text.ActualWidth <= 0))
      {
         throw new InvalidOperationException("Text must wrap within the reading area.");
      }
      const double NoHorizontalChange = -1;
      provider.SetScrollPercent(NoHorizontalChange, 100);
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
      while(Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) > 1)
      {
         await Task.Delay(16, timeout.Token);
      }
      var last = (TextBlock)body.Children.Last();
      double bottom = last.TransformToVisual(scroll).TransformPoint(new Windows.Foundation.Point(0, last.ActualHeight)).Y;
      if(!last.Text.Contains(finalText, StringComparison.Ordinal) || bottom <= 0 || bottom > scroll.ActualHeight + 1)
      {
         throw new InvalidOperationException($"The final text containing {finalText} was not reachable.");
      }
      using SoftwareBitmap end = await WindowFrame.ReadAsync(this);
      await SaveAsync(end, capture);
   }



   /// <summary>Check that copying a support address leaves the dialog usable.</summary>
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



   /// <summary>Keep help and update prompts from competing for the same window.</summary>
   private async Task<WeakReference<UpdatePrompt>> CheckUpdateOverlapAsync(Task link, TaskCompletionSource<bool> pending)
   {
      Exception? failure = null;
      using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot, Activity);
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
      return new WeakReference<UpdatePrompt>(prompt);
   }
}
