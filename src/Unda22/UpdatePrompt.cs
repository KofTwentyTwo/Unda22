/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>One dialog per foreground check. Cancel or closing the player retires any pending request.</summary>
internal sealed class UpdatePrompt : IDisposable
{
   internal delegate Task<UpdateResult> Check(string token, Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken);



   private readonly CancellationTokenSource _lifetime = new();
   private readonly ContentDialog _dialog;
   private TaskCompletionSource<bool>? _answer;



   internal UpdatePrompt(XamlRoot root)
   {
      _dialog = new ContentDialog
      {
         XamlRoot = root,
         Title = "Check for updates",
         CloseButtonText = "Cancel",
         DefaultButton = ContentDialogButton.Close,
         RequestedTheme = ElementTheme.Dark,
      };
      _dialog.PrimaryButtonClick += OnConfirm;
      _dialog.Closing += OnClosing;
   }



   /// <summary>Keep credential input out of settings, command lines and error messages.</summary>
   internal async Task<bool> ShowAsync(Check run)
   {
      var password = new PasswordBox
      {
         Header = "Read-only Gitea token",
         PlaceholderText = "For git.kof22.com",
         PasswordRevealMode = PasswordRevealMode.Hidden,
         MaxLength = 512,
      };
      Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(password, "ListenerToken");
      var intro = new StackPanel { Spacing = 16 };
      intro.Children.Add(new TextBlock
      {
         Text = "Unda22 checks your private releases only when you ask. Your token is used for this check and is never saved.",
         TextWrapping = TextWrapping.Wrap,
      });
      intro.Children.Add(password);
      Task<bool> check = AskAsync(intro, "Check");
      _dialog.IsPrimaryButtonEnabled = false;
      void EnableCheck(object sender, RoutedEventArgs args) =>
         _dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(password.Password);

      password.PasswordChanged += EnableCheck;
      Task<ContentDialogResult> visible = _dialog.ShowAsync().AsTask();
      bool restart = false;
      try
      {
         Task first = await Task.WhenAny(visible, check);
         password.PasswordChanged -= EnableCheck;
         if(first == check && await check && !_lifetime.IsCancellationRequested)
         {
            string token = password.Password;
            password.Password = "";
            Busy("Checking the installed version and private releases…");
            UpdateResult result = await run(token, ConfirmAsync, _lifetime.Token);
            restart = result == UpdateResult.Restarting;
            ShowOutcome(result);
         }
      }
      catch(OperationCanceledException) when(_lifetime.IsCancellationRequested)
      {
         // A listener cancellation never stops the audio session.
      }
      catch(Exception)
      {
         Finish("Update unavailable", "Unda22 couldn’t verify the update. Check your read access and connection, or use a signed offline installer. You can keep listening.");
      }
      finally
      {
         password.Password = "";
      }

      if(restart && !_lifetime.IsCancellationRequested)
      {
         _dialog.Hide();
      }
      await visible;
      return restart;
   }



   /// <summary>Keep a verified package launch failure distinct from a failed download or trust check.</summary>
   private void ShowOutcome(UpdateResult result)
   {
      if(result == UpdateResult.Current)
      {
         Finish("You’re up to date", "There’s no newer release for this channel.");
      }
      else if(result == UpdateResult.LaunchFailed)
      {
         Finish("Updater couldn’t start", "Your session is still open. Choose Check for updates to try again, or use the signed offline installer.");
      }
   }



   private async Task<bool> ConfirmAsync(UpdateOffer offer, UpdateStep step)
   {
      bool download = step == UpdateStep.Download;
      _dialog.Title = $"Unda22 {offer.Version}";
      _dialog.CloseButtonText = "Later";
      string message = download
         ? $"Download and verify the {offer.SetupSize / 1048576.0:F1} MiB installer? Music keeps playing until you choose to restart."
         : "Windows verified the publisher and Unda22 checked the package. Restarting ends this session and saves your player settings.";
      bool accepted = await AskAsync(message, download ? "Download" : "Restart and install");
      if(accepted)
      {
         Busy(download ? "Downloading and verifying the update…" : "Checking the release before restart…");
      }
      return accepted;
   }



   private Task<bool> AskAsync(object content, string action)
   {
      _lifetime.Token.ThrowIfCancellationRequested();
      _dialog.Content = content;
      _dialog.PrimaryButtonText = action;
      _dialog.IsPrimaryButtonEnabled = true;
      _answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      return _answer.Task;
   }



   private void OnConfirm(ContentDialog sender, ContentDialogButtonClickEventArgs args)
   {
      args.Cancel = true;
      sender.IsPrimaryButtonEnabled = false;
      _answer?.TrySetResult(true);
      _answer = null;
   }



   private void Busy(string message)
   {
      _dialog.PrimaryButtonText = "";
      _dialog.Content = message;
      _dialog.CloseButtonText = "Cancel";
   }



   private void Finish(string title, string message)
   {
      if(!_lifetime.IsCancellationRequested)
      {
         _dialog.Title = title;
         _dialog.PrimaryButtonText = "";
         _dialog.Content = message;
         _dialog.CloseButtonText = "Done";
      }
   }



   private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
   {
      _lifetime.Cancel();
      _answer?.TrySetResult(false);
   }



   internal void Cancel() => _dialog.Hide();



   public void Dispose()
   {
      _dialog.PrimaryButtonClick -= OnConfirm;
      _dialog.Closing -= OnClosing;
      _lifetime.Dispose();
   }
}
