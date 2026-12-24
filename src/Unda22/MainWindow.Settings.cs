/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Settings;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Keep settings, listening guidance and support actions accessible from the player.</summary>
public sealed partial class MainWindow
{
   /// <summary>Explain why the set name stays fixed.</summary>
   private const string BlueHourHelp = "Blue Hour is one continuous set. The title stays the same as the music changes. Each session takes a different path.";



   /// <summary>Describe how pause and tray playback affect elapsed time.</summary>
   private const string ClockHelp = "The clock shows listening time in hours, minutes and seconds. It stops on pause and keeps counting while you listen in the tray.";



   /// <summary>Explain mode selection and the pending indicator.</summary>
   private const string FlowHelp = "Deep Focus softens the lead. Less melody keeps just its opening notes. The arrow shows what follows Release or Move on during a hold.";



   /// <summary>Relate the tempo to bars and phrases.</summary>
   private const string PulseHelp = "120 beats per minute is two beats a second. Four beats make a bar and eight bars make a phrase.";



   /// <summary>Explain the home key in the listening guide.</summary>
   private const string KeyHelp = "F sharp minor is the home key. The chords move away from it and return as the set develops.";



   /// <summary>Describe what the visual meters measure.</summary>
   private const string VisualsHelp = "Show Blue Hour, Hi-Fi Spectrum or Stereo VU in the player or full screen. Both meters follow the music before volume control.";



   /// <summary>Expose automatic checks only for verified installations.</summary>
   private readonly MenuFlyoutItem _automaticItem = new() { Text = "Automatic update checks…", Visibility = Visibility.Collapsed };



   /// <summary>Share the current offer between settings and tray.</summary>
   private readonly MenuFlyoutItem _updatesItem = new() { Visibility = Visibility.Collapsed };



   /// <summary>Keep both menus synchronized when the update state changes.</summary>
   private readonly PlayerTrayMenu? _trayMenu;



   /// <summary>Prevent overlapping help prompts.</summary>
   private ContentDialog? _helpDialog;



   /// <summary>Ignore stale completions after the help view changes.</summary>
   private int _helpVersion;



   /// <summary>Use one command so opening a prompt from either menu disables a second request.</summary>
   private void EnableUpdateActions(Func<Task> check)
   {
      _updatesItem.Command = new AsyncRelayCommand(check);
      _updatesItem.Visibility = _automaticItem.Visibility = Visibility.Visible;
      _trayMenu?.EnableUpdates(_updatesItem);
   }



   /// <summary>Keep tray, keyboard and pointer users informed before either exit action.</summary>
   private void ShowUpdateNotice(string? version)
   {
      _updatesItem.Text = version is null ? "Check for updates…" : $"Install {version} now…";
      _trayMenu?.SetUpdateNotice(_updatesItem.Text, version is not null);
      Gear.Glyph = version is null ? "\uE713" : "\uE896";
      AutomationProperties.SetName(SettingsButton, version is null ? "Settings" : "Settings, update available");
      AutomationProperties.SetName(QuitButton, version is null ? "Quit Unda22" : "Quit and update Unda22");
      Explain(SettingsButton, version is null ? "Personalize the player, read the listening guide or get help." :
         $"Unda22 {version} is ready. Restart now or install when you quit.");
      string quit = Model.HasEngine ? "Quit stops the music. Closing the window keeps it playing in the tray." : "Close Unda22.";
      Explain(QuitButton, version is null ? quit : $"Quit and install Unda22 {version} without restarting the player.");
   }



   /// <summary>Use the session preference when arranging the notes panel.</summary>
   private bool ShowNotes => _settings.ShowNotes;



   /// <summary>Give pointer and assistive technology users the same control guidance.</summary>
   private void ExplainPlayer()
   {
      Explain(Heading, BlueHourHelp);
      Explain(ModeButton, FlowHelp);
      Explain(Tempo, PulseHelp);
      Explain(ElapsedTime, ClockHelp);
      Explain(KeyLabel, KeyHelp);
      Explain(Transport, "Play or pause this set. Pausing keeps your place.");
      Explain(VolumeSlider, "Adjust this player from silence to full volume. Use the arrow keys for one percent steps.");
      Explain(VisualsButton, VisualsHelp);
      ShowUpdateNotice(null);
   }



   /// <summary>Synchronize the Settings toggles with the mode chosen in the player.</summary>
   private void AddListeningOptions(MenuFlyout menu)
   {
      var focus = new ToggleMenuFlyoutItem { Text = "Deep Focus", IsEnabled = Model.HasEngine };
      AutomationProperties.SetAutomationId(focus, "DeepFocus");
      var less = new ToggleMenuFlyoutItem { Text = "Less melody", IsEnabled = Model.HasEngine };
      AutomationProperties.SetAutomationId(less, "LessMelody");
      menu.Opening += (_, _) =>
      {
         focus.IsChecked = Model.SelectedMode == PhraseRequest.ModeDeepFocus;
         less.IsChecked = Model.SelectedMode == PhraseRequest.ModeLessMelody;
      };
      focus.Click += (_, _) =>
      {
         less.IsChecked = false;
         Model.SetMode(focus.IsChecked ? PhraseRequest.ModeDeepFocus : PhraseRequest.ModeFlow);
      };
      less.Click += (_, _) =>
      {
         focus.IsChecked = false;
         Model.SetMode(less.IsChecked ? PhraseRequest.ModeLessMelody : PhraseRequest.ModeFlow);
      };
      menu.Items.Add(focus);
      menu.Items.Add(less);
   }



   /// <summary>Bind menu actions to this session and the local preferences store.</summary>
   private MenuFlyout SettingsMenu(Uri repository, Func<Uri, Task<bool>> openLink, Func<Task> showLog, Func<Task> showAbout)
   {
      MenuFlyout menu = PlayerMenu.Create();
      menu.Items.Add(ThemeMenu());
      menu.Items.Add(RateMenu());
      AddListeningOptions(menu);
      menu.Items.Add(Preference("DJ notes", "ShowNotes", _settings.ShowNotes, enabled =>
      {
         _settings.ShowNotes = enabled;
         ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
      }));
      menu.Items.Add(Preference("Show splash at startup", "ShowSplash", _settings.ShowSplashScreen, enabled => _settings.ShowSplashScreen = enabled));
      AutomationProperties.SetAutomationId(_updatesItem, "CheckUpdates");
      menu.Items.Add(_updatesItem);
      AutomationProperties.SetAutomationId(_automaticItem, "AutomaticUpdates");
      menu.Items.Add(_automaticItem);
      menu.Items.Add(new MenuFlyoutSeparator());
      Add("Listening guide", "Guide", ShowGuideAsync);
      Add("Activity log", "ActivityLog", showLog);
      Add("Support", "Support", () => OpenHelpAsync("/src/branch/main/docs/Windows-player.md"));
      Add("Issues", "Issues", () => OpenHelpAsync("/issues"));
      Add("Report an issue", "ReportIssue", () => OpenHelpAsync("/issues/new"));
      menu.Items.Add(new MenuFlyoutSeparator());
      Add("About Unda22", "About", showAbout);
      return menu;

      ///////////////////////////////////////////////////////////////
      // Resolve support links relative to the configured project. //
      ///////////////////////////////////////////////////////////////
      Task OpenHelpAsync(string suffix) => OpenLinkAsync(new Uri(repository.AbsoluteUri + suffix), openLink);

      /////////////////////////////////////////////////////////////////
      // Route each menu selection through one asynchronous command. //
      /////////////////////////////////////////////////////////////////
      void Add(string label, string id, Func<Task> handler)
      {
         var item = new MenuFlyoutItem { Text = label };
         AutomationProperties.SetAutomationId(item, id);
         item.Command = new AsyncRelayCommand(() =>
         {
            Activity.Info($"Settings · Selected {label.TrimEnd('…')}.");
            return handler();
         });
         menu.Items.Add(item);
      }
   }



   /// <summary>Apply theme changes immediately and remember the selected radio item.</summary>
   private MenuFlyoutSubItem ThemeMenu()
   {
      var theme = new MenuFlyoutSubItem { Text = "Theme" };
      AutomationProperties.SetAutomationId(theme, "PlayerTheme");
      foreach(AppTheme choice in Enum.GetValues<AppTheme>())
      {
         var option = new RadioMenuFlyoutItem { Text = choice.ToString(), GroupName = "PlayerTheme", IsChecked = _settings.ThemeKind == choice };
         option.Click += (_, _) =>
         {
            _settings.ThemeKind = choice;
            Activity.Info($"Settings · Theme changed to {choice}.");
            ApplyPlayerTheme();
            SavePreferences();
         };
         theme.Items.Add(option);
      }
      return theme;
   }



   /// <summary>Defer source quality changes until the next engine creation.</summary>
   private MenuFlyoutSubItem RateMenu()
   {
      var rate = new MenuFlyoutSubItem { Text = "Audio quality on next launch" };
      AutomationProperties.SetAutomationId(rate, "SourceRate");
      foreach(bool reference in new[] { false, true })
      {
         var option = new RadioMenuFlyoutItem
         {
            Text = reference ? "96 kHz · Reference" : "48 kHz · Hi-Fi",
            GroupName = "SourceRate",
            IsChecked = _settings.ReferenceRate == reference,
         };
         option.Click += (_, _) =>
         {
            _confirmRate |= _settings.ReferenceRate != reference;
            _settings.ReferenceRate = reference;
            SavePreferences();
         };
         rate.Items.Add(option);
      }
      return rate;
   }



   /// <summary>Reuse control help for automation and the visible tooltip.</summary>
   private static void Explain(FrameworkElement element, string message)
   {
      AutomationProperties.SetHelpText(element, message);
      ToolTipService.SetToolTip(element, new ToolTip { Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 } });
   }



   /// <summary>Persist a checkable preference after applying its change.</summary>
   private ToggleMenuFlyoutItem Preference(string text, string id, bool value, Action<bool> changed)
   {
      var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = value };
      AutomationProperties.SetAutomationId(item, id);
      item.Click += (_, _) =>
      {
         changed(item.IsChecked);
         Activity.Info($"Settings · {text} {(item.IsChecked ? "on" : "off")}.");
         SavePreferences();
      };
      return item;
   }



   /// <summary>Flag a rate selection that takes effect next launch.</summary>
   private bool _confirmRate;



   /// <summary>Avoid repeated reports of the same persistence failure.</summary>
   private bool _saveFailed;



   /// <summary>Keep update consent on the same save path as gain, theme and launch preferences.</summary>
   private UpdatePreferences CreateUpdatePreferences() => new(_settings, () => SavePreferences(startupCheck: true));



   /// <summary>Confirm changes after the file replacement succeeds, including recovery on tray close or Quit.</summary>
   private bool SavePreferences(bool startupCheck = false)
   {
      _settings.Volume = Model.Volume;
      _settings.LastAudibleVolume = Model.LastAudibleVolume;
      if(!_settings.TrySave(_store.Save))
      {
         if(startupCheck)
         {
            Activity.Warning(_settings.CheckForUpdatesOnStartup
               ? "Updates · Could not enable startup checks. Checks are off for this session."
               : "Updates · Could not save the opt-out. Checks are off for this session only.");
         }
         else if(!_saveFailed)
         {
            Activity.Warning("Settings · Could not save preferences. Check free space and write access to the settings folder.");
         }
         _saveFailed = true;
         return false;
      }

      if(_confirmRate)
      {
         Activity.Info(_settings.ReferenceRate
            ? "Settings · Next session will use 96 kHz."
            : "Settings · Next session will use 48 kHz.");
      }
      else if(_saveFailed)
      {
         Activity.Info("Settings · Preferences saved after an earlier failure.");
      }
      _saveFailed = _confirmRate = false;
      return true;
   }



   /// <summary>Keep AppKit in charge of the log, its filter state and single-window activation.</summary>
   private LogWindow ShowActivityLog(AppInfo product)
   {
      var viewer = LogWindow.ShowSingle(Activity, product);
      if(viewer.Content is FrameworkElement root && root.GetBindingExpression(FrameworkElement.RequestedThemeProperty) is null)
      {
         Bind(FrameworkElement.RequestedThemeProperty, nameof(PlayerRoot.RequestedTheme));
         if(root is Panel)
         {
            Bind(Panel.BackgroundProperty, nameof(PlayerRoot.Background));
         }

         ////////////////////////////////////////////////////////////
         // Follow the player theme across a separate visual tree. //
         ////////////////////////////////////////////////////////////
         void Bind(DependencyProperty property, string source)
         {
            root.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
            {
               Source = PlayerRoot,
               Path = new PropertyPath(source),
               Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
            });
         }
      }
      return viewer;
   }



   /// <summary>Apply the saved theme to the player surface.</summary>
   private void ApplyPlayerTheme()
   {
      WinUIShell.ApplyTheme(PlayerRoot, _settings.ThemeKind);
      OnThemeChanged(PlayerRoot, EventArgs.Empty);
   }



   /// <summary>Refresh dependent surfaces when the effective theme changes.</summary>
   private void OnThemeChanged(FrameworkElement sender, object args)
   {
      bool light = Viewport.Visibility == Visibility.Visible && sender.ActualTheme == ElementTheme.Light;
      AppWindow.TitleBar.ButtonForegroundColor = light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
   }



   /// <summary>Retire active help and any delayed browser fallback before hiding or closing the window.</summary>
   private void DismissHelp()
   {
      ++_helpVersion;
      _helpDialog?.Hide();
   }



   /// <summary>Handle a failed external launch within the player.</summary>
   private async Task OpenLinkAsync(Uri uri, Func<Uri, Task<bool>> launch)
   {
      int version = ++_helpVersion;
      try
      {
         if(await launch(uri))
         {
            return;
         }
      }
      catch(Exception error) when(error is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException)
      {
         // Windows could not start the browser. Offer the address for copying.
      }
      if(version == _helpVersion)
      {
         Activity.Warning("Support · Windows could not open the requested page.");
         await ShowHelpAsync("Open this link in a browser",
            new TextBlock { Text = uri.AbsoluteUri, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
      }
   }



   /// <summary>Keep one help dialog active for the current window.</summary>
   private async Task ShowHelpAsync(string title, FrameworkElement content)
   {
      if(_helpDialog is not null || DialogGuard.IsDialogOpen)
      {
         return;
      }
      int version = ++_helpVersion;
      _helpDialog = new ContentDialog
      {
         XamlRoot = PlayerRoot.XamlRoot,
         RequestedTheme = PlayerRoot.ActualTheme,
         Title = title,
         CloseButtonText = "Done",
         Content = content,
      };
      try
      {
         await DialogGuard.ShowAsync(_helpDialog);
      }
      catch(System.Runtime.InteropServices.COMException) when(version != _helpVersion)
      {
         // The XAML root was retired during dismissal.
      }
      finally
      {
         _helpDialog = null;
      }
   }



   /// <summary>Give the guide the first tab stop so the scroll keys work as soon as it opens.</summary>
   private Task ShowGuideAsync()
   {
      var body = new StackPanel { Spacing = 14 };
      if(ShowNotes && Model.HasEngine)
      {
         // Keep this passage still while the listener reads, even if the next phrase starts.
         var heading = new TextBlock
         {
            Text = "DJ notes",
            TextWrapping = TextWrapping.Wrap,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
         };
         AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
         var detail = new TextBlock { Text = Model.Notes.Detail, TextWrapping = TextWrapping.Wrap };
         AutomationProperties.SetAutomationId(detail, "GuideNotes");
         AutomationProperties.SetName(detail, detail.Text.Replace("♯", " sharp", StringComparison.Ordinal)
            .Replace(" · ", ", ", StringComparison.Ordinal));
         body.Children.Add(heading);
         body.Children.Add(detail);
      }
      AddParagraph(BlueHourHelp);
      AddParagraph(FlowHelp);
      AddParagraph(PulseHelp);
      AddParagraph(KeyHelp);
      AddParagraph(ClockHelp);
      var output = new TextBlock { TextWrapping = TextWrapping.Wrap };
      output.SetBinding(TextBlock.TextProperty, new Microsoft.UI.Xaml.Data.Binding
      {
         Source = Model,
         Path = new PropertyPath(nameof(PlayerViewModel.QualityHelp)),
         Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay,
      });
      body.Children.Add(output);
      AddParagraph("Source is the rate Unda22 uses to generate 32-bit float stereo. Windows mix is the rate Windows uses to combine sound from apps on this output.");
      AddParagraph("Open Visuals to change scenes while you listen. Use “Show in” to choose the player or a full-screen display. Choose Off for audio only. In full screen, move the pointer or press a key to reveal the controls.");
      AddParagraph("In Settings → Audio quality on next launch, choose 96 kHz or use 48 kHz to save CPU. Closing the window keeps the music playing in the tray. Press Ctrl+Q to quit, then reopen Unda22 to use the new rate.");
      var guide = new ScrollViewer
      {
         Content = body,
         MaxHeight = 420,
         IsTabStop = true,
         UseSystemFocusVisuals = true,
         Padding = new Thickness(10, 6, 16, 6),
         CornerRadius = new CornerRadius(4),
      };
      AutomationProperties.SetAutomationId(guide, "ListeningGuide");
      AutomationProperties.SetName(guide, "Music and player controls");
      AutomationProperties.SetHelpText(guide, "Use the arrow keys or Page Up and Page Down to scroll. Press Tab for Done.");
      return ShowHelpAsync("Listening guide", guide);

      ////////////////////////////////////////////////////////
      // Wrap guide text within the available dialog width. //
      ////////////////////////////////////////////////////////
      void AddParagraph(string text) => body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
   }
}
