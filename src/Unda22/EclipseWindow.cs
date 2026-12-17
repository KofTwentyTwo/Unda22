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
   private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
   private readonly SwapChainPanel _panel = new();
   private readonly Button _exit = new();
   private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _idle;
   private readonly DisplayArea _area;
   private readonly PresentationSurface _surface;
   private readonly string _name;
   private bool _disposed;
   private bool _announced;



   /// <summary>Position before entering full screen. Only the control overlay uses XAML.</summary>
   internal EclipseWindow(DisplayArea area, PlayerViewModel? meterSource)
   {
      _area = area;
      _surface = new PresentationSurface(this, _panel, () =>
      {
         Failed = true;
         Close();
      }, meterSource);
      _queue = DispatcherQueue;
      _name = meterSource is null ? "Blue Hour" : "Hi-Fi Spectrum";
      Title = _name + " · Unda22";
      var root = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black), IsTabStop = true, UseSystemFocusVisuals = false };
      // Do not show the automatic Esc tooltip over the scene when the pointer comes to rest.
      root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
      AutomationProperties.SetAcceleratorKey(_exit, "Esc");
      AutomationProperties.SetName(root, _name + ". Press Escape to exit full screen.");
      root.Children.Add(_panel);
      _exit.Content = "Exit full screen   Esc";
      _exit.HorizontalAlignment = HorizontalAlignment.Right;
      _exit.VerticalAlignment = VerticalAlignment.Top;
      _exit.Margin = new Thickness(24);
      AutomationProperties.SetAutomationId(_exit, "ExitVisuals");
      root.Children.Add(_exit);
      Content = root;
      _idle = _queue.CreateTimer();
      _idle.Interval = TimeSpan.FromSeconds(3);
      _idle.IsRepeating = false;
      _idle.Tick += HideControls;
      root.PointerMoved += RevealOnMotion;
      root.KeyDown += OnKey;
      _exit.Click += OnExit;
      var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
      escape.Invoked += OnEscape;
      root.KeyboardAccelerators.Add(escape);
      AppWindow.MoveAndResize(area.WorkArea);
      AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
      VisibilityChanged += OnVisibility;
      Closed += OnClosed;
   }



   /// <summary>Allow the player to report a graphics problem while keeping the music running.</summary>
   internal bool Failed { get; private set; }



   /// <summary>Expose the submitted count for the integration test and diagnostic panel.</summary>
   internal long Draws => _surface.Draws;



   /// <summary>Read this view's current presentation state on the dispatcher.</summary>
   internal (string State, int Width, int Height, int Rate) Presentation => _surface.Presentation;



   /// <summary>Only a value copy crosses from the player to the renderer.</summary>
   internal void Publish(PlaybackInfo info)
   {
      _surface.Publish(info);
      if(Draws > 0 && !_announced)
      {
         _announced = true;
         ((App)Application.Current).Activity.Info("The first " + _name + " frame was presented.");
         AutomationProperties.SetHelpText(_exit, "Rendering " + _name);
         _idle.Start();
      }
   }



   /// <summary>Start one worker on activation and retire it whenever the window is hidden.</summary>
   private void OnVisibility(object sender, WindowVisibilityChangedEventArgs args)
   {
      if(!args.Visible)
      {
         _surface.Stop();
      }
      else
      {
         Start();
      }
   }



   /// <summary>Initial activation can precede the first visibility event on Windows.</summary>
   internal void Start()
   {
      if(!_disposed)
      {
         _surface.Start(_area.OuterBounds);
      }
   }



   /// <summary>Pointer activity reveals the single non-musical control.</summary>
   private void RevealOnMotion(object sender, PointerRoutedEventArgs args) => Reveal();



   /// <summary>Any key reveals controls. The Escape accelerator works without pointer input.</summary>
   private void OnKey(object sender, KeyRoutedEventArgs args)
   {
      if(args.Key == VirtualKey.Escape)
      {
         return;
      }
      bool hidden = _exit.Visibility == Visibility.Collapsed;
      Reveal();
      if(hidden)
      {
         _exit.Focus(FocusState.Keyboard);
         args.Handled = true;
      }
   }



   /// <summary>Renew the idle timeout without queuing animations.</summary>
   private void Reveal()
   {
      _exit.Visibility = Visibility.Visible;
      _idle.Stop();
      _idle.Start();
   }



   /// <summary>Retire the input target as well as its image. Escape stays on the scene root.</summary>
   private void HideControls(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args) => _exit.Visibility = Visibility.Collapsed;



   /// <summary>Exit only the presentation.</summary>
   private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
   {
      args.Handled = true;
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
      _idle.Stop();
      _idle.Tick -= HideControls;
      VisibilityChanged -= OnVisibility;
      _surface.Dispose();
   }
}
