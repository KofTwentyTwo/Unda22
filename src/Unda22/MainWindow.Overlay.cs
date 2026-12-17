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

public sealed partial class MainWindow
{
   private BlueHourOverlay? _overlay;



   private static IActivityLog Activity => ((App)Application.Current).Activity;



   private Task ShowAboutAsync()
   {
      ShowOverlay(about: true);
      return Task.CompletedTask;
   }



   /// <summary>Keep the existing window, title bar, audio session and AppKit profile.</summary>
   private void ShowOverlay(bool about, Task<AudioDiscovery>? discovery = null)
   {
      if(_closed || _overlay is not null)
      {
         return;
      }
      Activity.Info(about ? "About · Opening the credits." : "Startup · Showing the Blue Hour splash.");
      var view = new BlueHourOverlay(Program.Product, about ? 0 : _settings.SplashMilliseconds,
         () => Model.Snapshot, OverlayVisible, Activity)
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
         if(!_closed)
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



   private bool OverlayVisible()
   {
      PointInt32 position = AppWindow.Position;
      SizeInt32 size = AppWindow.Size;
      return !SceneVisibility.Covered(WinRT.Interop.WindowNative.GetWindowHandle(this),
         new RectInt32(position.X, position.Y, size.Width, size.Height));
   }
}
