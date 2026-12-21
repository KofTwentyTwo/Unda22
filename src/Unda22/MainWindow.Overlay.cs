/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Windows.System;


namespace Unda22;

/// <summary>Coordinate startup and About with the main player.</summary>
public sealed partial class MainWindow
{
   /// <summary>Own only one startup or About overlay at a time.</summary>
   private BlueHourOverlay? _overlay;



   /// <summary>Route window diagnostics to the application log.</summary>
   private static IActivityLog Activity => ((App)Application.Current).Activity;



   /// <summary>Bind Windows actions once and start device discovery even when the splash is disabled.</summary>
   private void SetUpShell()
   {
      ExplainPlayer();
      _automaticItem.Click += OnAutomaticUpdates;
      SettingsButton.Flyout = SettingsMenu(Program.Product.RepositoryUrl!,
         LaunchBrowserAsync, ShowLog, ShowAboutAsync);
      PlayerRoot.ActualThemeChanged += OnThemeChanged;
      ApplyPlayerTheme();
      Task<AudioDiscovery> discovery = AudioDiscovery.ScanAsync(Activity);
      if(_settings.ShowSplashScreen)
      {
         ShowOverlay(about: false, discovery);
      }

      ////////////////////////////////////////////////////
      // Open the activity log from the current window. //
      ////////////////////////////////////////////////////
      Task ShowLog()
      {
         ShowActivityLog(Program.Product);
         return Task.CompletedTask;
      }
   }



   /// <summary>Ask Windows to choose the browser only in response to a deliberate link activation.</summary>
   [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage(Justification = "Tests substitute the browser launcher to avoid opening external pages on the listener’s desktop.")]
   private static Task<bool> LaunchBrowserAsync(Uri uri) => Launcher.LaunchUriAsync(uri).AsTask();



   /// <summary>Show build and credit information without changing playback.</summary>
   private Task ShowAboutAsync()
   {
      ShowOverlay(about: true);
      return Task.CompletedTask;
   }



   /// <summary>Keep the existing window, title bar, audio session and AppKit profile.</summary>
   private void ShowOverlay(bool about, Task<AudioDiscovery>? discovery = null)
   {
      if(_sessionEnded || _overlay is not null)
      {
         return;
      }
      DismissHelp();
      Activity.Info(about ? "About · Opening the credits." : "Startup · Showing the Blue Hour splash.");
      var view = new BlueHourOverlay(Program.Build, about ? 0 : _settings.SplashMilliseconds,
         () => Model.Snapshot, OverlayVisible, Activity, uri => OpenLinkAsync(uri, LaunchBrowserAsync))
      {
         Discovery = discovery,
      };
      _overlay = view;
      if(about)
      {
         _timer.Interval = TimeSpan.FromMilliseconds(25);
      }
      _embedded?.Stop();
      Viewport.Visibility = Visibility.Collapsed;
      AppWindow.TitleBar.ButtonForegroundColor = Microsoft.UI.Colors.White;
      Grid.SetRowSpan(view, 2);
      var quit = new KeyboardAccelerator { Key = VirtualKey.Q, Modifiers = VirtualKeyModifiers.Control };
      quit.Invoked += (_, args) =>
      {
         args.Handled = true;
         Quit();
      };
      view.KeyboardAccelerators.Add(quit);
      view.Dismissed += (_, _) =>
      {
         _overlay = null;
         DismissHelp();
         if(!_sessionEnded)
         {
            PlayerRoot.Children.Remove(view);
            Viewport.Visibility = Visibility.Visible;
            OnThemeChanged(PlayerRoot, EventArgs.Empty);
            ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
            if(about)
            {
               _timer.Interval = TimeSpan.FromMilliseconds(_activeVisual is null ? 200 : 25);
               SettingsButton.Focus(FocusState.Programmatic);
            }
            Activity.Info(about ? "About · Closed the credits." : "Startup · Player shown.");
         }
      };
      PlayerRoot.Children.Add(view);
   }



   /// <summary>Avoid drawing the overlay while its host is hidden.</summary>
   private bool OverlayVisible()
   {
      PointInt32 position = AppWindow.Position;
      SizeInt32 size = AppWindow.Size;
      return !SceneVisibility.Covered(WinRT.Interop.WindowNative.GetWindowHandle(this),
         new RectInt32(position.X, position.Y, size.Width, size.Height));
   }
}
