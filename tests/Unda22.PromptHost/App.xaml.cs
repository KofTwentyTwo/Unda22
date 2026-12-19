/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Exercise the real update dialog without network access, credentials, disk writes or a helper process.</summary>
public sealed partial class PromptApp : Application
{
   /// <summary>Select the isolated prompt scenario.</summary>
   private readonly string _scenario = Environment.GetCommandLineArgs().Last();



   /// <summary>Retain the fixture window for the duration of the check.</summary>
   private Window? _window;



   /// <summary>Default to cancellation unless the scenario explicitly approves.</summary>
   private string _outcome = "cancel";



   /// <summary>Hold the active prompt until the scenario completes.</summary>
   private UpdatePrompt? _prompt;



   /// <summary>Host the real prompts in an isolated WinUI process.</summary>
   public PromptApp()
   {
      InitializeComponent();
   }



   /// <summary>Route the requested scenario after WinUI initializes.</summary>
   protected override void OnLaunched(LaunchActivatedEventArgs args)
   {
      if(_scenario is "layout" or "resize" or "picker" or "composition" or "overlay" or "audio" or "help" or "hover" or "drag" or "preferences" or "staged" or "downloading" or "consent")
      {
         _window = new MainWindow();
         _window.AppWindow.Move(new Windows.Graphics.PointInt32(-12000, -12000));
         _window.AppWindow.Show(activateWindow: false);
         return;
      }
      var root = new Grid();
      _window = new Window { Title = "Unda22 · Dialog test", Content = root };
      _window.AppWindow.Resize(new Windows.Graphics.SizeInt32(640, 560));
      root.Loaded += Show;
      _window.AppWindow.Move(new Windows.Graphics.PointInt32(-12000, -12000));
      _window.AppWindow.Show(activateWindow: false);
   }



   /// <summary>Keep the test window alive while the scenario runs.</summary>
   private async void Show(object sender, RoutedEventArgs args)
   {
      var root = (Grid)sender;
      root.Loaded -= Show;
      if(_scenario is "enable" or "disable" or "cancelOptions")
      {
         ContentDialog dialog = UpdatePrompt.Options(root, _scenario is "disable");
         ContentDialogResult? choice = await DialogGuard.ShowAsync(dialog);
         bool expected = choice == (_scenario is "cancelOptions" ? ContentDialogResult.None : ContentDialogResult.Primary);
         Environment.ExitCode = expected ? 0 : 1;
         _window!.Close();
         return;
      }
      var log = new TestActivityLog();
      using var prompt = new UpdatePrompt(root.XamlRoot, log);
      _prompt = prompt;
      bool restart = await prompt.ShowAsync(SimulateAsync, prepared: _scenario is "readyRestart" or "readyLater");
      _prompt = null;
      bool logged = _scenario is "failure"
         ? log.Errors is { Count: 1 } && log.Errors.Single() is "Updates · Manual check ended unexpectedly. Try again or use a signed offline installer."
         : log.Errors.IsEmpty;
      bool expectedRestart = _scenario is "restart" or "readyRestart";
      Environment.ExitCode = logged && string.Equals(_scenario, _outcome, StringComparison.Ordinal) && restart == expectedRestart ? 0 : 1;
      _window!.Close();
   }



   /// <summary>Drive the prompt with deterministic responses.</summary>
   private async Task<UpdateResult> SimulateAsync(Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken)
   {
      if(_scenario is "cancel")
      {
         await Task.Delay(Timeout.Infinite, cancellationToken);
      }

      if(_scenario is "close")
      {
         _prompt!.Cancel();
         _outcome = cancellationToken.IsCancellationRequested ? "close" : "still active";
         await Task.Delay(Timeout.Infinite, cancellationToken);
      }

      if(_scenario is "failure")
      {
         _outcome = "failure";
         throw new InvalidDataException("Private error local-fixture");
      }

      if(_scenario is "unavailable")
      {
         _outcome = _scenario;
         return UpdateResult.Unavailable;
      }

      if(_scenario is "conflict")
      {
         _outcome = _scenario;
         return UpdateResult.PackageConflict;
      }

      if(_scenario is "current")
      {
         _outcome = _scenario;
         return UpdateResult.Current;
      }

      return await DecisionsAsync(confirm, cancellationToken);
   }



   /// <summary>Simulate a ready package or an interactive transfer, without launching the updater.</summary>
   private async Task<UpdateResult> DecisionsAsync(Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken)
   {
      var offer = new UpdateOffer(1, "1.1.0", "", "", "", Guid.Empty, 104857600, "", 0, "");
      if(_scenario is "readyRestart" or "readyLater")
      {
         bool approved = await confirm(offer, UpdateStep.Restart);
         _outcome = approved ? "readyRestart" : "readyLater";
         return approved ? UpdateResult.Restarting : UpdateResult.Deferred;
      }
      _outcome = "decline";
      if(!await confirm(offer, UpdateStep.Download))
      {
         return UpdateResult.Deferred;
      }

      _prompt!.ReportDownload(20);
      if(_scenario is "interrupt")
      {
         _outcome = "interrupt";
         await Task.Delay(Timeout.Infinite, cancellationToken);
      }

      _prompt.ReportDownload(100);
      _outcome = "later";
      if(!await confirm(offer, UpdateStep.Restart))
      {
         return UpdateResult.Deferred;
      }

      if(_scenario is "launchFailure")
      {
         _outcome = "launchFailure";
         return UpdateResult.LaunchFailed;
      }

      _outcome = "restart";
      return UpdateResult.Restarting;
   }
}
