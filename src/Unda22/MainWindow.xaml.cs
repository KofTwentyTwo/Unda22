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
      _dispatcher = DispatcherQueue;
      Model = new PlayerViewModel(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))), _settings.Volume, _settings.ReferenceRate ? 96000u : 48000u);
      InitializeComponent();
      _feedbackObserver = Feedback.RegisterPropertyChangedCallback(TextBlock.TextProperty, OnFeedbackChanged);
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
      PopulateDisplays();
      if(Model.ToggleCommand.CanExecute(null))
      {
         _tray = new PlayerTray(Model, ShowPlayer, Quit);
         AppWindow.Closing += OnClosing;
         try
         {
            _media = new MediaControls(WinRT.Interop.WindowNative.GetWindowHandle(this), Model, DispatcherQueue);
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
      DiscoverUpdates();
   }



   /// <summary>The application model contains the commands and all device state.</summary>
   public PlayerViewModel Model { get; }



   /// <summary>Reopen only on explicit activation, including a second process launch.</summary>
   internal void ShowPlayer()
   {
      if(AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
      {
         presenter.Restore();
      }
      AppWindow.Show();
      Activate();
   }



   /// <summary>Use the window DPI before XAML has a root to report its scale.</summary>
   [System.Runtime.InteropServices.LibraryImport("user32.dll")]
   [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
   private static partial uint GetDpiForWindow(nint window);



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
      uint initialDpi = GetDpiForWindow(handle);
      Apply(initialDpi);
      // A move can change the monitor. Recalculate from the original saved rectangle on the destination.
      uint destinationDpi = GetDpiForWindow(handle);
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



   /// <summary>Some WinRT vector views expose indexed access without a working enumerable projection.</summary>
   private static DisplayArea[] ConnectedDisplays()
   {
      try
      {
         IReadOnlyList<DisplayArea> current = DisplayArea.FindAll();
         var copy = new DisplayArea[current.Count];
         for(int i = 0; i < copy.Length; ++i)
         {
            copy[i] = current[i];
         }
         return copy;
      }
      catch(Exception error) when(error is COMException or InvalidCastException)
      {
         return [DisplayArea.Primary];
      }
   }



   /// <summary>List only the currently connected displays and keep selection entirely optional.</summary>
   private void PopulateDisplays()
   {
      var menu = new MenuFlyout();
      AddScenes("In player", "InPlayer", null);
      DisplayArea[] displays = ConnectedDisplays();
      for(int i = 0; i < displays.Length; ++i)
      {
         DisplayArea area = displays[i];
         int index = i + 1;
         RectInt32 bounds = area.OuterBounds;
         string label = FormattableString.Invariant($"Full screen · Display {index}  ·  {bounds.Width} × {bounds.Height}");
         menu.Items.Add(new MenuFlyoutSeparator());
         AddScenes(area.IsPrimary ? label + "  ·  Primary" : label, "Display" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), area);
      }
      VisualsButton.Flyout = menu;
      VisualsButton.IsEnabled = Model.ToggleCommand.CanExecute(null);

      void AddScenes(string location, string id, DisplayArea? display)
      {
         foreach(PlayerScene scene in Enum.GetValues<PlayerScene>())
         {
            (string prefix, string glyph) = scene switch
            {
               PlayerScene.Spectrum => ("Spectrum", "\uE9D9"),
               PlayerScene.StereoVu => ("StereoVu", "\uEC4A"),
               _ => ("", "\uE8B9"),
            };
            var item = new MenuFlyoutItem
            {
               Text = scene.Label() + "  ·  " + location,
               Icon = new FontIcon { Glyph = glyph },
            };
            AutomationProperties.SetAutomationId(item, prefix + id);
            item.Click += (_, _) => OpenScene(display, scene);
            menu.Items.Add(item);
         }
      }
   }



   /// <summary>The selected monitor gets its own window. The music window never changes size.</summary>
   private void OpenScene(DisplayArea? area, PlayerScene choice)
   {
      if(_scene is not null || _embedded is not null)
      {
         return;
      }
      try
      {
         SceneNotice.Visibility = Visibility.Collapsed;
         if(area is null)
         {
            StartEmbedded(choice);
         }
         else
         {
            StartScene(area, choice);
         }
      }
      catch(Exception error) when(error is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException or DllNotFoundException)
      {
         ((App)Application.Current).Activity.Error("Could not load the Blue Hour renderer.", error);
         _scene?.Close();
         StopEmbedded();
         ReportSceneFailure("Visuals unavailable. Reinstall Unda22 to restore them.");
      }
      catch(Exception error) when(error is COMException or ArgumentException or InvalidOperationException)
      {
         ((App)Application.Current).Activity.Error("The selected screen is no longer available.", error);
         _scene?.Close();
         StopEmbedded();
         ReportSceneFailure("Display unavailable. Select a display to retry.");
      }
   }



   /// <summary>Keep display failures visible without replacing the audio status or stealing focus.</summary>
   private void ReportSceneFailure(string message)
   {
      SceneNotice.Text = message;
      SceneNotice.Visibility = Visibility.Visible;
      ToolTipService.SetToolTip(VisualsButton, message);
      Announce(SceneNotice);
   }



   /// <summary>Follow the actual bound text. Skip the initial label and the short transition to Playing.</summary>
   private static void OnFeedbackChanged(DependencyObject sender, DependencyProperty property)
   {
      if(sender is TextBlock text && text.IsLoaded && text.Text is not ("Ready" or "Starting"))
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
      var scene = new EclipseWindow(area, Model, choice);
      _scene = scene;
      // The tracing path must not load optional graphics code before a scene exists.
      _presentations ??= static () => Graphics.BlueHour.Presentations;
      scene.Closed += OnSceneClosed;
      scene.Publish(Model.Snapshot);
      ActivateVisuals();
      scene.Activate();
      scene.Start();
   }



   /// <summary>The player button is a second exit path for a remote display.</summary>
   private void OnStopVisuals(object sender, RoutedEventArgs args)
   {
      _scene?.Close();
      StopEmbedded();
   }



   /// <summary>Return to low-frequency transport updates without changing foreground focus.</summary>
   private void OnSceneClosed(object sender, WindowEventArgs args)
   {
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
            _scene?.Close();
            if(_embedded is null)
            {
               PopulateDisplays();
            }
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
      if(!_quitting)
      {
         args.Cancel = true;
         _updatePrompt?.Cancel();
         _scene?.Close();
         _embedded?.Stop();
         _settings.Volume = Model.Volume;
         _store.Save(_settings);
         sender.Hide();
      }
   }



   /// <summary>Allow keyboard and pointer users to exit directly from the player.</summary>
   private void OnQuit(object sender, RoutedEventArgs args) => Quit();



   /// <summary>Distinguish an intentional exit from ordinary window dismissal.</summary>
   private void Quit()
   {
      _quitting = true;
      Close();
   }



   /// <summary>Retire this window's native resources, including the media callback and notification icon.</summary>
   public void Dispose()
   {
      if(_closed)
      {
         return;
      }
      _closed = true;
      _updatePrompt?.Cancel();
      _scene?.Close();
      StopEmbedded();
      QuitButton.Click -= OnQuit;
      PlayerRoot.ActualThemeChanged -= OnThemeChanged;
      _updatesItem.Click -= OnUpdates;
      KofTwentyTwo.AppKit.WinUI.LogWindow.CloseCurrent();
      AppWindow.Closing -= OnClosing;
      _tray?.Dispose();
      _media?.Dispose();
      Feedback.UnregisterPropertyChangedCallback(TextBlock.TextProperty, _feedbackObserver);
      PlayerRoot.SizeChanged -= OnPlayerSizeChanged;
      Deck.SizeChanged -= FitVolume;
      NotesPanel.SizeChanged -= OnNotesSizeChanged;
      Transport.SizeChanged -= FitVolume;
      Readout.SizeChanged -= FitVolume;
      SystemEvents.PowerModeChanged -= OnPowerChanged;
      SystemEvents.DisplaySettingsChanged -= OnScreensChanged;
      AppWindow.Changed -= OnWindowChanged;
      _timer.Stop();
      _timer.Tick -= OnTick;
      _settings.Volume = Model.Volume;
      Model.Dispose();
      _store.Save(_settings);
   }
}
