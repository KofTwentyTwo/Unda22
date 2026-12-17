/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using KofTwentyTwo.AppKit.Settings;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

public sealed partial class MainWindow
{
   private const string BlueHourHelp = "Blue Hour is one continuous set, composed on this PC. A steady pulse grows into a melody, crests and settles into another phrase.";
   private const string FlowHelp = "Flow lets the music develop on its own. Stay here holds the groove. Move on asks for a new musical answer.";
   private const string PulseHelp = "120 beats per minute is two beats a second. Four beats make a bar and eight bars make a phrase.";
   private const string KeyHelp = "F sharp minor is the home key. The chords move away from it and return as the set develops.";
   private const string MixHelp = "Source is the native 32-bit float stereo render. 96 kHz uses more CPU than 48 kHz. Windows mixes apps at the rate set for this output. If the rates differ, Windows resamples the music. A higher mix rate adds no detail to the source.";
   private readonly MenuFlyoutItem _automaticItem = new() { Text = "Automatic update checks…", Visibility = Visibility.Collapsed };
   private readonly MenuFlyoutItem _updatesItem = new() { Text = "Check for updates…", Visibility = Visibility.Collapsed };



   /// <summary>Give hover, narration and the keyboard guide the same descriptions.</summary>
   private void SetUpShell()
   {
      ExplainPlayer();
      SettingsButton.Flyout = SettingsMenu();
      PlayerRoot.ActualThemeChanged += OnThemeChanged;
      ApplyPlayerTheme();
      Task<AudioDiscovery> discovery = AudioDiscovery.ScanAsync(Activity);
      if(_settings.ShowSplashScreen)
      {
         ShowOverlay(about: false, discovery);
      }
   }



   private bool ShowNotes => _settings.ShowNotes;



   private void ExplainPlayer()
   {
      Explain(Heading, BlueHourHelp);
      Explain(Flow, FlowHelp);
      Explain(Tempo, PulseHelp);
      Explain(KeyLabel, KeyHelp);
      Explain(QualityLabel, Model.HasEngine ? MixHelp : Model.Status);
      Explain(Transport, "Play or pause this set. Pausing keeps your place.");
      Explain(StayButton, "Hold the next eight-bar groove with small variations. Release returns to the longer build.");
      Explain(MoveButton, "Queue a new eight-bar answer at the next available phrase without changing tempo.");
      Explain(VolumeSlider, "Adjust this player from silence to full volume. Use the arrow keys for one percent steps.");
      Explain(NotesPanel, "Now describes the current phrase. Next shows a queued change or the distance to the next phrase.");
      Explain(VisualsButton, "Show Blue Hour, Hi-Fi Spectrum or Stereo VU in the player or full screen. Both meters follow the music before volume control.");
      Explain(SettingsButton, "Personalize the player, read the listening guide or get help.");
      Explain(QuitButton, Model.HasEngine ? "Quit stops the music. Closing the window keeps it playing in the tray." : "Close Unda22.");
   }



   private MenuFlyout SettingsMenu()
   {
      var menu = new MenuFlyout();
      var theme = new MenuFlyoutSubItem { Text = "Theme" };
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
      menu.Items.Add(theme);
      menu.Items.Add(RateMenu());
      menu.Items.Add(Preference("DJ notes", "ShowNotes", _settings.ShowNotes, enabled =>
      {
         _settings.ShowNotes = enabled;
         ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
      }));
      menu.Items.Add(Preference("Show splash at startup", "ShowSplash", _settings.ShowSplashScreen, enabled => _settings.ShowSplashScreen = enabled));
      AutomationProperties.SetAutomationId(_updatesItem, "CheckUpdates");
      _updatesItem.Click += OnUpdates;
      menu.Items.Add(_updatesItem);
      AutomationProperties.SetAutomationId(_automaticItem, "AutomaticUpdates");
      _automaticItem.Click += OnAutomaticUpdates;
      menu.Items.Add(_automaticItem);
      menu.Items.Add(new MenuFlyoutSeparator());
      Add("Listening guide", "Guide", ShowGuideAsync);
      Add("Activity log", "ActivityLog", ShowLog);
      Add("Support", "Support", () => OpenHelpAsync("/src/branch/main/docs/Windows-player.md"));
      Add("Issues", "Issues", () => OpenHelpAsync("/issues"));
      Add("Report an issue", "ReportIssue", () => OpenHelpAsync("/issues/new"));
      menu.Items.Add(new MenuFlyoutSeparator());
      Add("About Unda22", "About", ShowAboutAsync);
      return menu;

      static Task ShowLog()
      {
         LogWindow.ShowSingle(((App)Application.Current).Activity, Program.Product);
         return Task.CompletedTask;
      }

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
            _settings.ReferenceRate = reference;
            Activity.Info($"Settings · Next session will use {(reference ? 96 : 48)} kHz.");
            SavePreferences();
         };
         rate.Items.Add(option);
      }
      return rate;
   }



   private static void Explain(FrameworkElement element, string message)
   {
      AutomationProperties.SetHelpText(element, message);
      ToolTipService.SetToolTip(element, new ToolTip { Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 } });
   }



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



   private void SavePreferences()
   {
      _settings.Volume = Model.Volume;
      _store.Save(_settings);
   }



   private void ApplyPlayerTheme()
   {
      WinUIShell.ApplyTheme(PlayerRoot, _settings.ThemeKind);
      OnThemeChanged(PlayerRoot, EventArgs.Empty);
   }



   private void OnThemeChanged(FrameworkElement sender, object args)
   {
      AppWindow.TitleBar.ButtonForegroundColor = _overlay is null && sender.ActualTheme == ElementTheme.Light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
   }



   private async Task OpenHelpAsync(string suffix)
   {
      var uri = new Uri(Program.Product.RepositoryUrl!.AbsoluteUri + suffix);
      try
      {
         if(await Windows.System.Launcher.LaunchUriAsync(uri))
         {
            return;
         }
      }
      catch(System.Runtime.InteropServices.COMException)
      {
         // A system without a default browser can still copy the link.
      }
      if(!_closed)
      {
         await DialogGuard.ShowAsync(new ContentDialog
         {
            XamlRoot = PlayerRoot.XamlRoot,
            Title = "Open this link in a browser",
            CloseButtonText = "Done",
            Content = new TextBlock { Text = uri.AbsoluteUri, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
         });
      }
   }



   private Task<ContentDialogResult?> ShowGuideAsync()
   {
      var body = new StackPanel { Spacing = 14 };
      foreach(string text in new[] { BlueHourHelp, FlowHelp, PulseHelp, KeyHelp, MixHelp,
         "Open Visuals to change scenes while you listen. Show in moves the scene between the player and full screen. Choose Off for audio only. Move the pointer in full screen to reveal Visuals and Exit.",
         "Choose 48 or 96 kHz in Settings. Use Ctrl+Q to quit and reopen for a new set at that rate. Closing the window keeps playing in the tray." })
      {
         body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
      }
      return DialogGuard.ShowAsync(new ContentDialog
      {
         XamlRoot = PlayerRoot.XamlRoot,
         Title = "Listening guide",
         CloseButtonText = "Done",
         Content = new ScrollViewer { Content = body, MaxHeight = 420 },
      });
   }
}
