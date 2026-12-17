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
using Unda22.Graphics;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using WinRT;
using VirtualKey = Windows.System.VirtualKey;


namespace Unda22;

/// <summary>One independently disposable, full-screen presentation surface on the selected output.</summary>
internal sealed class EclipseWindow : Window, IDisposable
{
   private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
   private readonly SwapChainPanel _panel = new();
   private readonly Button _exit = new();
   private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _idle;
   private readonly SceneFeed _feed = new();
   private readonly DisplayArea _area;
   private readonly bool _reduced = !new UISettings().AnimationsEnabled;
   private CancellationTokenSource? _source;
   private bool _disposed;
   private bool _announced;
   private long _nextVisibilityCheck;
   private RectInt32 _bounds;



   /// <summary>Position before entering full screen. Only the control overlay uses XAML.</summary>
   internal EclipseWindow(DisplayArea area)
   {
      _area = area;
      _queue = DispatcherQueue;
      Title = "Blue Hour · Unda22";
      var root = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black), IsTabStop = true, UseSystemFocusVisuals = false };
      AutomationProperties.SetName(root, "Blue Hour. Press Escape to exit full screen.");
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
   internal long Draws => _feed.Draws;



   /// <summary>Read this view's current presentation state on the dispatcher.</summary>
   internal (string State, int Width, int Height, int Rate) Presentation =>
      (PresentationState(), _bounds.Width, _bounds.Height, _feed.TargetRate);



   /// <summary>Distinguish a hidden window from an opaque window in front of a live surface.</summary>
   private string PresentationState()
   {
      if(_source is null || SceneVisibility.Hidden(WinRT.Interop.WindowNative.GetWindowHandle(this)))
      {
         return "hidden";
      }
      return _feed.Covered ? "covered" : Draws == 0 ? "starting" : "visible";
   }



   /// <summary>Only a value copy crosses from the player to the renderer.</summary>
   internal void Publish(PlaybackInfo info)
   {
      _feed.Publish(info);
      if(_source is not null && Environment.TickCount64 >= _nextVisibilityCheck)
      {
         _nextVisibilityCheck = Environment.TickCount64 + 250;
         _feed.Covered = SceneVisibility.Covered(WinRT.Interop.WindowNative.GetWindowHandle(this), _bounds);
      }
      if(Draws > 0 && !_announced)
      {
         _announced = true;
         ((App)Application.Current).Activity.Info("The first Blue Hour frame was presented.");
         AutomationProperties.SetHelpText(_exit, "Rendering Blue Hour");
         _idle.Start();
      }
   }



   /// <summary>Start one worker on activation and retire it whenever the window is hidden.</summary>
   private void OnVisibility(object sender, WindowVisibilityChangedEventArgs args)
   {
      if(!args.Visible)
      {
         Stop();
      }
      else
      {
         Start();
      }
   }



   /// <summary>Initial activation can precede the first visibility event on Windows.</summary>
   internal void Start()
   {
      if(!_disposed && _source is null)
      {
         _feed.Covered = false;
         _bounds = _area.OuterBounds;
         ((App)Application.Current).Activity.Info("Creating the Blue Hour presentation surface.");
         _source = new CancellationTokenSource();
         _ = RenderAsync(_source, _bounds);
      }
   }



   /// <summary>Run creation, draw and disposal on a worker. Keep errors local to this view.</summary>
   private async Task RenderAsync(CancellationTokenSource source, RectInt32 bounds)
   {
      CancellationToken token = source.Token;
      try
      {
         await Task.Run(() => BlueHour.Run(_feed, bounds.Width, bounds.Height, _reduced, surface => Bind(surface, token), token), token).ConfigureAwait(true);
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         // A hide or explicit exit retired the worker.
      }
      catch(Exception error)
      {
         if(!token.IsCancellationRequested)
         {
            ((App)Application.Current).Activity.Error("Could not present the Blue Hour scene.", error);
            Failed = true;
            Close();
         }
      }
      finally
      {
         source.Dispose();
      }
   }



   /// <summary>Hold the worker's COM reference until XAML owns its own reference or cancels.</summary>
   private void Bind(nint surface, CancellationToken token)
   {
      var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      if(!_queue.TryEnqueue(() =>
      {
         if(token.IsCancellationRequested)
         {
            attached.TrySetCanceled(token);
            return;
         }
         try
         {
            _panel.As<ISwapChainPanelNative>().SetSwapChain(surface);
            attached.SetResult();
         }
         catch(Exception error)
         {
            attached.TrySetException(error);
         }
      }))
      {
         throw new InvalidOperationException("The graphics window is no longer available.");
      }
      attached.Task.Wait(token);
   }



   /// <summary>Cancel future frames and release the presentation surface before closing.</summary>
   private void Stop()
   {
      if(_source is not null)
      {
         _source.Cancel();
         _source = null;
         try
         {
            _panel.As<ISwapChainPanelNative>().SetSwapChain(0);
         }
         catch(Exception error) when(error is System.Runtime.InteropServices.COMException or InvalidCastException)
         {
            ((App)Application.Current).Activity.Error("The presentation surface was already unavailable during exit.", error);
         }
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
      Stop();
   }
}
