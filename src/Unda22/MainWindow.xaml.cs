/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using KofTwentyTwo.AppKit.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Windows.Graphics;


namespace Unda22;

/// <summary>Connect the native window lifetime and system notifications to a single player.</summary>
public sealed partial class MainWindow : Window, IDisposable
{
   private readonly SettingsStore<PlayerSettings> _store;
   private readonly PlayerSettings _settings;
   private readonly DispatcherQueueTimer _timer;
   private readonly DispatcherQueue _dispatcher;
   private readonly long _feedbackObserver;
   private readonly PlayerTray? _tray;
   private readonly MediaControls? _media;
   private EclipseWindow? _scene;
   private MiniPlayer? _mini;
   private Func<long>? _presentations;
   private bool _quitting;
   private bool _closed;
   private readonly bool _trace = string.Equals(Environment.GetEnvironmentVariable("UNDA22_TRACE"), "1", StringComparison.Ordinal);
   private long _nextTrace;



   /// <summary>Start in silence, visible on a connected monitor, with the previous volume already applied.</summary>
   internal MainWindow(SettingsStore<PlayerSettings> store)
   {
      _store = store;
      _settings = store.Load();
      Activity.Info($"Startup · {Program.Product.DisplayName} {Program.Build.Version}. Theme {_settings.ThemeKind}. Notes {_settings.ShowNotes}. Splash {_settings.ShowSplashScreen}.");
      _dispatcher = DispatcherQueue;
      Model = new PlayerViewModel(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))), _settings.Volume, _settings.ReferenceRate ? 96000u : 48000u, Activity);
      InitializeComponent();
      _feedbackObserver = Feedback.RegisterPropertyChangedCallback(AutomationProperties.NameProperty, OnFeedbackChanged);
      ObserveLayout();
      Title = Program.Product.DisplayName;
      AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "app.ico"));
      ExtendsContentIntoTitleBar = true;
      SetTitleBar(DragRegion);
      AppWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
      AppWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
      AppWindow.TitleBar.ButtonForegroundColor = Microsoft.UI.Colors.White;
      RestoreBounds();
      AppWindow.Changed += OnWindowChanged;
      QuitButton.Click += OnQuit;
      SetUpShell();
      VisualsButton.Flyout = CreatePicker();
      if(Model.HasEngine)
      {
         _tray = new PlayerTray(Model, ShowMini, ShowPlayer, Quit, Activity);
         AppWindow.Closing += OnClosing;
         try
         {
            _media = new MediaControls(WinRT.Interop.WindowNative.GetWindowHandle(this), Model, DispatcherQueue);
            Activity.Info("Shell · Windows media controls ready.");
         }
         catch(COMException error)
         {
            ((App)Application.Current).Activity.Error("Windows media controls unavailable.", error);
         }
      }
      ObserveAutomaticWake();
      SubscribeToSystemEvents();
      _timer = _dispatcher.CreateTimer();
      _timer.Interval = TimeSpan.FromMilliseconds(200);
      _timer.Tick += OnTick;
      _timer.Start();
      if(Model.HasEngine && _settings.Visual is { } style)
      {
         ChangeVisual(style, null);
      }
      DiscoverUpdates();
   }



   /// <summary>The application model contains the commands and all device state.</summary>
   public PlayerViewModel Model { get; }



   /// <summary>Open a second view of this session without waking the main visual surface.</summary>
   private void ShowMini(Guid icon)
   {
      _mini ??= new MiniPlayer(Model, ShowPlayer);
      _mini.ShowAt(icon, PlayerRoot.ActualTheme);
      Activity.Info("Window · Showing the mini player.");
   }



   /// <summary>Reopen only on explicit activation, including a second process launch.</summary>
   internal void ShowPlayer()
   {
      _mini?.AppWindow.Hide();
      if(AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
      {
         presenter.Restore();
      }
      Activity.Info("Window · Showing the player.");
      PlayerActivation.Raise(this);
   }



   /// <summary>Bring saved coordinates back onto the nearest reachable work area.</summary>
   private void RestoreBounds()
   {
      if(AppWindow.Presenter is OverlappedPresenter presenter)
      {
         // WinUI scales presenter constraints. MoveAndResize below takes physical pixels.
         presenter.PreferredMinimumWidth = WindowBounds.MinimumWidth;
         presenter.PreferredMinimumHeight = WindowBounds.MinimumHeight;
      }
      WindowBounds? saved = _settings.Bounds;
      DisplayArea area = saved is { } b
         ? DisplayArea.GetFromRect(new RectInt32(b.X, b.Y, b.Width, b.Height), DisplayAreaFallback.Nearest)
         : DisplayArea.Primary;
      RectInt32 work = area.WorkArea;
      var available = new WindowBounds(work.X, work.Y, work.Width, work.Height);
      nint handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
      uint initialDpi = PlayerActivation.GetDpiForWindow(handle);
      Apply(initialDpi);
      // A move can change the monitor. Recalculate from the original saved rectangle on the destination.
      uint destinationDpi = PlayerActivation.GetDpiForWindow(handle);
      if(destinationDpi != initialDpi)
      {
         Apply(destinationDpi);
      }

      void Apply(uint dpi)
      {
         var result = WindowBounds.Place(saved, available, dpi / 96.0);
         AppWindow.MoveAndResize(new RectInt32(result.X, result.Y, result.Width, result.Height));
      }
   }



   /// <summary>Keep only normal bounds. Ignore the shell's minimized sentinel coordinates.</summary>
   private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
   {
      if((args.DidPositionChange || args.DidSizeChange) && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
      {
         _settings.Bounds = new WindowBounds(sender.Position.X, sender.Position.Y, sender.Size.Width, sender.Size.Height);
      }
   }



   /// <summary>Read observational state. The engine runs independently of this timer.</summary>
   private void OnTick(DispatcherQueueTimer sender, object args)
   {
      Model.Refresh();
      _scene?.Publish(Model.Snapshot);
      PublishEmbedded(Model.Snapshot);
      long now = Environment.TickCount64;
      if(_trace && now >= _nextTrace)
      {
         _nextTrace = now + 500;
         RecordPerformance(now, Model.Snapshot);
      }
   }



   /// <summary>Opt in to local counters. Never read or write files on the audio or graphics worker.</summary>
   private void RecordPerformance(long now, PlaybackInfo info)
   {
      (string view, int width, int height, int rate) = _scene?.Presentation ?? _embedded?.Presentation ?? (AppWindow.IsVisible ? "off" : "tray", 0, 0, 0);
      long draws = _presentations?.Invoke() ?? 0;
      ((App)Application.Current).Activity.Info(FormattableString.Invariant($"Performance {now},{info.Position},{draws},{info.Underruns},{info.LateRenders},{view},{width},{height},{rate}"));
   }



   /// <summary>Keep display failures visible without replacing the audio status or stealing focus.</summary>
   private void ReportSceneFailure(string message)
   {
      SceneNotice.Text = message;
      SceneNotice.Visibility = Visibility.Visible;
      ToolTipService.SetToolTip(VisualsButton, message);
      Announce(SceneNotice);
   }



   /// <summary>The full announcement changes even when the visible state stays Paused after a wake.</summary>
   private static void OnFeedbackChanged(DependencyObject sender, DependencyProperty property)
   {
      string name = AutomationProperties.GetName(sender);
      if(sender is TextBlock text && text.IsLoaded
         && !string.Equals(name, "Ready", StringComparison.Ordinal) && !string.Equals(name, "Starting", StringComparison.Ordinal))
      {
         Announce(text);
      }
   }



   /// <summary>Notify a listening screen reader without moving focus from the user's current control.</summary>
   private static void Announce(TextBlock region)
   {
      if(AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
      {
         AutomationPeer? peer = FrameworkElementAutomationPeer.CreatePeerForElement(region);
         peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
      }
   }



   /// <summary>Show the overlay only after constructing the optional surface.</summary>
   private void StartScene(DisplayArea area, PlayerScene choice)
   {
      var scene = new EclipseWindow(area, Model, choice, CreatePicker());
      _scene = scene;
      // The tracing path must not load optional graphics code before a scene exists.
      _presentations ??= static () => Graphics.BlueHour.Presentations;
      scene.Closed += OnSceneClosed;
      scene.Publish(Model.Snapshot);
      scene.Activate();
   }



   /// <summary>Return to low-frequency transport updates without changing foreground focus.</summary>
   private void OnSceneClosed(object sender, WindowEventArgs args)
   {
      if(!ReferenceEquals(sender, _scene))
      {
         return;
      }
      bool failed = _scene?.Failed == true;
      _scene = null;
      if(!_closed)
      {
         ResetVisuals();
         if(failed)
         {
            ReportSceneFailure("Visuals unavailable. Try again or reinstall Unda22.");
         }
      }
   }



   /// <summary>Receive notifications on the system event thread and explicitly enqueue UI work.</summary>
   private void SubscribeToSystemEvents()
   {
      // SystemEvents calls Send on the captured context. WinUI rejects Send and the subscription is lost.
      SynchronizationContext? previous = SynchronizationContext.Current;
      try
      {
         SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
         SystemEvents.DisplaySettingsChanged += OnScreensChanged;
         SystemEvents.PowerModeChanged += OnPowerChanged;
      }
      finally
      {
         SynchronizationContext.SetSynchronizationContext(previous);
      }
   }



   /// <summary>Repair placement when the listener disconnects a display.</summary>
   private void OnScreensChanged(object? sender, EventArgs args)
   {
      _dispatcher.TryEnqueue(() =>
      {
         if(!_closed)
         {
            Activity.Info("Displays · Screen configuration changed. Checking window placement.");
            _scene?.Close();
            VisualsButton.Flyout?.Hide();
         }
         if(!_closed && AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
         {
            RestoreBounds();
         }
      });
   }



   /// <summary>Keep the original HWND, transport and view state when closing to the tray.</summary>
   private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
   {
      if(_quitting && _pendingUpdate is not null && !_automaticCheck.IsCompleted)
      {
         args.Cancel = true;
         return;
      }
      if(!_quitting)
      {
         args.Cancel = true;
         _overlay?.Dispose();
         DismissHelp();
         _updatePrompt?.Cancel();
         _updateOptions?.Hide();
         _scene?.Close();
         _embedded?.Stop();
         if(_tray is { IsAvailable: true })
         {
            sender.Hide();
            Activity.Info("Window · Minimized to the tray.");
         }
         else if(sender.Presenter is OverlappedPresenter presenter)
         {
            presenter.Minimize();
            Activity.Info("Window · Tray unavailable. Minimized to the taskbar.");
         }
         SavePreferences();
      }
   }



   /// <summary>Allow keyboard and pointer users to exit directly from the player.</summary>
   private void OnQuit(object sender, RoutedEventArgs args) => Quit();



   /// <summary>Distinguish an intentional exit from ordinary window dismissal.</summary>
   private void Quit() => _ = QuitAsync();



   private async Task QuitAsync()
   {
      if(_quitting)
      {
         return;
      }
      _quitting = true;
      if(_startupCheck is { IsCancellationRequested: false } pending && _pendingUpdate is { } update)
      {
         update.TryInstallOnQuit();
         pending.CancelAfter(TimeSpan.FromSeconds(6));
         await _automaticCheck;
      }
      if(!_closed)
      {
         Close();
      }
   }



   /// <summary>Retire this window's native resources, including the media callback and notification icon.</summary>
   public void Dispose()
   {
      if(_closed)
      {
         return;
      }
      _closed = true;
      DismissHelp();
      _overlay?.Dispose();
      _startupCheck?.Cancel();
      _updateOptions?.Hide();
      _updatePrompt?.Cancel();
      _scene?.Close();
      StopEmbedded();
      QuitButton.Click -= OnQuit;
      PlayerRoot.ActualThemeChanged -= OnThemeChanged;
      _updatesItem.Click -= OnUpdates;
      _automaticItem.Click -= OnAutomaticUpdates;
      KofTwentyTwo.AppKit.WinUI.LogWindow.CloseCurrent();
      AppWindow.Closing -= OnClosing;
      _tray?.Dispose();
      _mini?.Retire();
      _media?.Dispose();
      Feedback.UnregisterPropertyChangedCallback(AutomationProperties.NameProperty, _feedbackObserver);
      PlayerRoot.SizeChanged -= OnPlayerSizeChanged;
      Deck.SizeChanged -= FitVolume;
      Details.SizeChanged -= OnDetailsSizeChanged;
      Transport.SizeChanged -= FitVolume;
      Readout.SizeChanged -= FitVolume;
      SystemEvents.PowerModeChanged -= OnPowerChanged;
      SystemEvents.DisplaySettingsChanged -= OnScreensChanged;
      AppWindow.Changed -= OnWindowChanged;
      _timer.Stop();
      _timer.Tick -= OnTick;
      Model.Dispose();
      Activity.Info("Shutdown · Audio, visuals and tray released.");
      SavePreferences();
   }
}
