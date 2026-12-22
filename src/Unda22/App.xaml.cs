/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Settings;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;


namespace Unda22;

/// <summary>Start one offline session and keep the UI bound to it through later activations.</summary>
public sealed partial class App : Application, IDisposable
{
   /// <summary>Signal used to bring an existing instance forward.</summary>
   private readonly EventWaitHandle _activation;



   /// <summary>Keep one settings store for the application lifetime.</summary>
   private readonly SettingsStore<PlayerSettings> _settings;



   /// <summary>Local activity sink shared with the window.</summary>
   private readonly IActivityLog _log;



   /// <summary>Retain the main window when it hides in the tray.</summary>
   private MainWindow? _window;



   /// <summary>Unregister the activation wait during shutdown.</summary>
   private RegisteredWaitHandle? _registration;



   /// <summary>Record failures of optional Windows features without interrupting audio.</summary>
   internal IActivityLog Activity => _log;



   /// <summary>Initialize AppKit with the same per-user path for logs, preferences and test isolation.</summary>
   internal App(EventWaitHandle activation)
   {
      InitializeComponent();
      _activation = activation;
      AppInfo info = Program.Product;
      var paths = new AppPaths(info);
      _settings = new SettingsStore<PlayerSettings>(paths.SettingsFile, PlayerJsonContext.Default.PlayerSettings);
      _log = FileActivityLog.ForApp(info, paths);
      WinUIShell.InstallCrashNet(this, () => _log);
   }



   /// <summary>Listen for intentional second launches only while the window is alive.</summary>
   protected override void OnLaunched(LaunchActivatedEventArgs args)
   {
      _window = new MainWindow(_settings);
      _window.Closed += OnClosed;
      Microsoft.UI.Dispatching.DispatcherQueue queue = _window.DispatcherQueue;
      _registration = ThreadPool.RegisterWaitForSingleObject(_activation, (_, _) => queue.TryEnqueue(() => _window?.ShowPlayer()), null, Timeout.Infinite, executeOnlyOnce: false);
      _window.Activate();
   }



   /// <summary>Retire the launch listener before the dispatcher shuts down.</summary>
   private void OnClosed(object sender, WindowEventArgs args) => Dispose();



   /// <summary>Stop new activations before disposing the sole window and its player.</summary>
   public void Dispose()
   {
      _registration?.Unregister(null);
      _registration = null;
      _window?.Dispose();
      _window = null;
   }
}
