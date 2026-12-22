/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VirtualKey = Windows.System.VirtualKey;


namespace Unda22;

/// <summary>One independently disposable, full-screen presentation surface on the selected output.</summary>
internal sealed class EclipseWindow : Window, IDisposable
{
   /// <summary>Hide controls after the user stops interacting.</summary>
   private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _idle;



   /// <summary>Keep transport controls separate from the rendered scene.</summary>
   private readonly FullScreenControls _overlay;



   /// <summary>Share scene selection with the main window.</summary>
   private readonly Flyout _picker;



   /// <summary>Own drawing resources for the chosen display.</summary>
   private readonly PresentationSurface _surface;



   /// <summary>Display identity for presentation feedback.</summary>
   private string _name;



   /// <summary>Ignore callbacks after window teardown.</summary>
   private bool _disposed;



   /// <summary>Avoid duplicate accessibility announcements.</summary>
   private bool _announced;



   /// <summary>Position before entering full screen. Only the control overlay uses XAML.</summary>
   internal EclipseWindow(DisplayArea area, PlayerViewModel player, PlayerScene choice, Flyout picker)
   {
      try
      {
         _picker = picker;
         var panel = new SwapChainPanel();
         _surface = new PresentationSurface(this, panel, () =>
         {
            Failed = true;
            Close();
         }, player, choice);
         _name = choice.Label();
         Title = _name + " · Unda22";
         var root = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black), IsTabStop = true, UseSystemFocusVisuals = false };
         // Do not show the automatic Esc tooltip over the scene when the pointer comes to rest.
         root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
         AutomationProperties.SetName(root, _name + ". Press Escape to exit full screen.");
         root.Children.Add(panel);
         _overlay = new FullScreenControls(picker);
         root.Children.Add(_overlay);
         Content = root;
         _idle = DispatcherQueue.CreateTimer();
         _idle.Interval = TimeSpan.FromSeconds(3);
         _idle.IsRepeating = false;
         AppWindow.MoveAndResize(area.WorkArea);
         AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
         ConnectControls(root);
         VisibilityChanged += OnVisibility;
         Closed += OnClosed;
      }
      catch
      {
         // WinUI already owns a native window, even though the caller never received it.
         _surface?.Dispose();
         Close();
         throw;
      }
   }



   /// <summary>Wire the picker and input handlers after the window has a working presentation surface.</summary>
   private void ConnectControls(Grid root)
   {
      _idle.Tick += HideControls;
      _picker.Opened += (_, _) => _idle.Stop();
      _picker.Closed += (_, _) => Reveal();
      root.PointerMoved += RevealOnMotion;
      root.KeyDown += OnKey;
      _overlay.Exit.Click += OnExit;
      var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
      escape.Invoked += OnEscape;
      root.KeyboardAccelerators.Add(escape);
   }



   /// <summary>Allow the player to report a graphics problem while keeping the music running.</summary>
   internal bool Failed { get; private set; }



   /// <summary>Expose the submitted count for the integration test and diagnostic panel.</summary>
   internal long Draws => _surface.Draws;



   /// <summary>Read this view's current presentation state on the dispatcher.</summary>
   internal (string State, int Width, int Height, int Rate) Presentation => _surface.Presentation;



   /// <summary>Keep the window and display in place while switching the shader.</summary>
   internal void Select(PlayerScene choice)
   {
      _surface.Select(choice);
      _name = choice.Label();
      Title = _name + " · Unda22";
      AutomationProperties.SetName(Content, _name + ". Press Escape to exit full screen.");
      AutomationProperties.SetHelpText(_overlay.Exit, "Rendering " + _name);
   }



   /// <summary>Only a value copy crosses from the player to the renderer.</summary>
   internal void Publish(PlaybackInfo info)
   {
      if(_disposed || !AppWindow.IsVisible)
      {
         return;
      }
      _surface.Publish(info);
      _surface.Start(AppWindow.Position);
      if(Draws > 0 && !_announced)
      {
         _announced = true;
         ((App)Application.Current).Activity.Info("The first " + _name + " frame was presented.");
         AutomationProperties.SetHelpText(_overlay.Exit, "Rendering " + _name);
         Reveal();
      }
   }



   /// <summary>Retire the worker as soon as the window hides. The next visible update measures the new panel.</summary>
   private void OnVisibility(object sender, WindowVisibilityChangedEventArgs args)
   {
      if(!args.Visible)
      {
         _surface.Stop();
      }
   }



   /// <summary>Pointer activity reveals the presentation controls.</summary>
   private void RevealOnMotion(object sender, PointerRoutedEventArgs args) => Reveal();



   /// <summary>Any key reveals controls. The Escape accelerator works without pointer input.</summary>
   private void OnKey(object sender, KeyRoutedEventArgs args)
   {
      if(args.Key == VirtualKey.Escape)
      {
         return;
      }
      bool hidden = _overlay.Visibility == Visibility.Collapsed;
      Reveal();
      if(hidden)
      {
         _overlay.Exit.Focus(FocusState.Keyboard);
         args.Handled = true;
      }
   }



   /// <summary>Renew the idle timeout without queuing animations.</summary>
   private void Reveal()
   {
      if(_disposed || _picker.IsOpen)
      {
         return;
      }
      _overlay.Visibility = Visibility.Visible;
      _idle.Stop();
      _idle.Start();
   }



   /// <summary>Retire the input target as well as its image. Escape stays on the scene root.</summary>
   private void HideControls(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args) => _overlay.Visibility = Visibility.Collapsed;



   /// <summary>Exit only the presentation.</summary>
   private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
   {
      args.Handled = true;
      if(_picker.IsOpen)
      {
         _picker.Hide();
         return;
      }
      Close();
   }



   /// <summary>Return to audio-only playback.</summary>
   private void OnExit(object sender, RoutedEventArgs args) => Close();



   /// <summary>Ensure external window closure also retires the worker.</summary>
   private void OnClosed(object sender, WindowEventArgs args) => Dispose();



   /// <summary>Dispose on the UI thread without joining a GPU driver call.</summary>
   public void Dispose()
   {
      if(_disposed)
      {
         return;
      }
      _disposed = true;
      _picker.Hide();
      _idle.Stop();
      _idle.Tick -= HideControls;
      VisibilityChanged -= OnVisibility;
      _surface.Dispose();
   }
}
