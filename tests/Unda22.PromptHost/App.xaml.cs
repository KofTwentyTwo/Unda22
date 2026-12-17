/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Exercise the real update dialog without network access, credentials, disk writes or a helper process.</summary>
public sealed partial class PromptApp : Application
{
   private readonly string _scenario = Environment.GetCommandLineArgs().Last();
   private Window? _window;
   private string _outcome = "cancel";
   private UpdatePrompt? _prompt;



   public PromptApp()
   {
      InitializeComponent();
   }



   protected override void OnLaunched(LaunchActivatedEventArgs args)
   {
      if(_scenario is "layout" or "resize" or "composition" or "overlay")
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



   /// <summary>Set the inert value on the owning dispatcher after the test verifies the empty, protected field.</summary>
   private static async Task SupplyFixtureAsync(Grid root)
   {
      using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Unda22.PromptHost.{Environment.ProcessId}");
      if(!await Task.Run(() => signal.WaitOne(TimeSpan.FromSeconds(15))))
      {
         return;
      }
      PasswordBox input = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot)
         .SelectMany(popup => MainWindow.Descendants(popup.Child)).OfType<PasswordBox>().Single();
      input.Password = "local-fixture";
   }



   private async void Show(object sender, RoutedEventArgs args)
   {
      var root = (Grid)sender;
      root.Loaded -= Show;
      if(_scenario is not ("cancel" or "forget" or "saved"))
      {
         _ = SupplyFixtureAsync(root);
      }
      if(_scenario is "save" or "forget")
      {
         PasswordBox input = UpdatePrompt.TokenInput();
         ContentDialog dialog = UpdatePrompt.Options(root, input, _scenario is "forget");
         ContentDialogResult choice = await dialog.ShowAsync();
         bool expected = _scenario is "forget" ? choice == ContentDialogResult.Secondary && input.Password.Length == 0 :
            choice == ContentDialogResult.Primary && input.Password is "local-fixture";
         Environment.ExitCode = expected ? 0 : 1;
         _window!.Close();
         return;
      }
      using var prompt = new UpdatePrompt(root.XamlRoot);
      _prompt = prompt;
      bool restart = await prompt.ShowAsync(SimulateAsync, _scenario is "saved" ? "local-fixture" : null);
      _prompt = null;
      Environment.ExitCode = string.Equals(_scenario, _outcome, StringComparison.Ordinal) && restart == (_scenario is "restart") ? 0 : 1;
      _window!.Close();
   }



   private async Task<UpdateResult> SimulateAsync(string token, Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken)
   {
      if(token is not "local-fixture")
      {
         throw new InvalidDataException();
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

      if(_scenario is "current" or "saved")
      {
         _outcome = _scenario;
         return UpdateResult.Current;
      }

      var offer = new UpdateOffer(1, "1.1.0", "", "", "", Guid.Empty, 104857600, "", 0, "");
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
