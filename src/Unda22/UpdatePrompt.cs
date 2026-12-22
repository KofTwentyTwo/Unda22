/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;


namespace Unda22;

/// <summary>One dialog per foreground check. Cancel or closing the player retires any pending request.</summary>
internal sealed class UpdatePrompt : IDisposable
{
   /// <summary>Let the update operation request explicit approval at each step.</summary>
   internal delegate Task<UpdateResult> Check(Func<UpdateOffer, UpdateStep, Task<bool>> confirm, CancellationToken cancellationToken);



   /// <summary>Cancel work when the prompt is withdrawn.</summary>
   private readonly CancellationTokenSource _lifetime = new();



   /// <summary>Report exceptional dialog failures without logging untrusted content.</summary>
   private readonly IActivityLog _log;



   /// <summary>Keep the same dialog through each stage of approval.</summary>
   private readonly UpdateDialog _dialog;



   /// <summary>Complete one outstanding decision from the UI thread.</summary>
   private TaskCompletionSource<bool>? _answer;



   /// <summary>Distinguish an active transfer from a pending decision.</summary>
   private bool _downloading;



   /// <summary>Share the player log so even a failed dialog callback leaves a safe diagnostic.</summary>
   internal UpdatePrompt(XamlRoot root, IActivityLog log)
   {
      _log = log;
      _dialog = new UpdateDialog
      {
         XamlRoot = root,
         RequestedTheme = root.Content is FrameworkElement content ? content.ActualTheme : ElementTheme.Default,
      };
      _dialog.SetHeading("Check for updates");
      _dialog.PrimaryButtonClick += OnConfirm;
      _dialog.Closing += OnClosing;
   }



   /// <summary>Explain the scope of automatic update checks.</summary>
   internal static ContentDialog Options(FrameworkElement root, bool enabled)
   {
      var dialog = new UpdateDialog
      {
         XamlRoot = root.XamlRoot,
         RequestedTheme = root.ActualTheme,
         PrimaryButtonText = enabled ? "Turn off" : "Turn on",
      };
      dialog.SetHeading("Automatic update checks");
      dialog.SetMessage((enabled ? "On. " : "Off. ") +
         "Check git.kof22.com for updates when Unda22 starts. No account is needed. " +
         "Download signed updates for this channel and install when you choose Quit. Music keeps playing until then.");
      return dialog;
   }



   /// <summary>A prepared download needs only the restart decision. A manual check also asks before download.</summary>
   internal async Task<bool> ShowAsync(Check run, bool prepared = false, bool restoring = false)
   {
      if(restoring)
      {
         await WaitForPaintAsync();
         if(_lifetime.IsCancellationRequested || !_dialog.XamlRoot.IsHostVisible)
         {
            return false;
         }
      }
      Busy(prepared ? "Your update is ready." : "Checking for updates…");
      var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      _dialog.Opened += (_, _) => opened.TrySetResult();
      Task<ContentDialogResult?> visible = DialogGuard.ShowAsync(_dialog);
      if(await Task.WhenAny(visible, opened.Task) == visible)
      {
         await visible;
         return false;
      }
      if(restoring)
      {
         await WaitForPaintAsync();
      }
      if(_lifetime.IsCancellationRequested)
      {
         _dialog.Hide();
         await visible;
         return false;
      }
      bool restart = false;
      try
      {
         UpdateResult result = await run((offer, step) => ConfirmAsync(offer, step, prepared), _lifetime.Token);
         restart = result == UpdateResult.Restarting;
         ShowOutcome(result);
      }
      catch(OperationCanceledException) when(_lifetime.IsCancellationRequested)
      {
         // A listener cancellation never stops the audio session.
      }
      catch(Exception)
      {
         _log.Error("Updates · Manual check ended unexpectedly. Try again or use a signed offline installer.");
         ShowOutcome(UpdateResult.Unavailable);
      }

      if(restart && !_lifetime.IsCancellationRequested)
      {
         _dialog.Hide();
      }
      await visible;
      return restart;
   }



   /// <summary>Allow a complete composition pass for the restored player or its newly opened dialog.</summary>
   private async Task WaitForPaintAsync()
   {
      var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      int frames = 0;
      void OnRendering(object? sender, object args)
      {
         if(++frames == 2)
         {
            ready.TrySetResult();
         }
      }

      CompositionTarget.Rendering += OnRendering;
      try
      {
         await ready.Task.WaitAsync(TimeSpan.FromSeconds(1), _lifetime.Token);
      }
      catch(OperationCanceledException) when(_lifetime.IsCancellationRequested)
      {
         // Closing to the tray while restoring also cancels the check.
      }
      catch(TimeoutException)
      {
         _log.Warning("Updates � Rendering delayed after tray restore.");
      }
      finally
      {
         CompositionTarget.Rendering -= OnRendering;
      }
   }



   /// <summary>Keep a verified package launch failure distinct from a failed download or trust check.</summary>
   private void ShowOutcome(UpdateResult result)
   {
      if(result == UpdateResult.Current)
      {
         Finish("You’re up to date", "There’s no newer release for this channel.");
      }
      else if(result == UpdateResult.Unavailable)
      {
         Finish("Update unavailable", "Unda22 couldn’t verify the update. Check your connection or use a signed offline installer. You can keep listening.");
      }
      else if(result == UpdateResult.LaunchFailed)
      {
         Finish("Updater couldn’t start", "Your session is still open. Choose Check for updates to try again, or use the signed offline installer.");
      }
      else if(result == UpdateResult.PackageConflict)
      {
         Finish("Update needs a manual install", "A saved update doesn’t match this release. You can keep listening. Open Settings → Support for installer links, then quit Unda22 before installing.");
      }
   }



   /// <summary>Choose the prompt appropriate to the current stage of the offer.</summary>
   private async Task<bool> ConfirmAsync(UpdateOffer offer, UpdateStep step, bool prepared)
   {
      _downloading = false;
      bool download = step == UpdateStep.Download;
      _dialog.SetHeading($"Unda22 {offer.Version}");
      _dialog.CloseButtonText = "Later";
      string message = step switch
      {
         UpdateStep.Download => $"Download and verify the {offer.SetupSize / 1048576.0:F1} MiB installer? Music keeps playing until you choose to restart.",
         _ when prepared => "Your update is ready. Restarting ends this session and saves your settings. Choose Later to install when you quit.",
         _ => "Windows verified the publisher and Unda22 checked the package. Restarting ends this session and saves your player settings.",
      };
      bool accepted = await AskAsync(message, download ? "Download" : "Restart and install");
      if(accepted)
      {
         _downloading = download;
         Busy(download ? "Downloading and verifying the update…" : "Checking the release before restart…");
      }
      return accepted;
   }



   /// <summary>Ignore queued progress after cancellation or the next consent prompt.</summary>
   internal void ReportDownload(int percent)
   {
      if(_downloading && !_lifetime.IsCancellationRequested)
      {
         _dialog.SetMessage(percent < 100 ? $"Downloading update… {percent}%" : "Verifying the publisher and package…");
      }
   }



   /// <summary>Wait for the user to accept or dismiss one proposed action.</summary>
   private Task<bool> AskAsync(string content, string action)
   {
      _lifetime.Token.ThrowIfCancellationRequested();
      _dialog.SetMessage(content);
      _dialog.PrimaryButtonText = action;
      _dialog.IsPrimaryButtonEnabled = true;
      _answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      return _answer.Task;
   }



   /// <summary>Complete only the decision currently displayed.</summary>
   private void OnConfirm(ContentDialog sender, ContentDialogButtonClickEventArgs args)
   {
      args.Cancel = true;
      sender.IsPrimaryButtonEnabled = false;
      _answer?.TrySetResult(true);
      _answer = null;
   }



   /// <summary>Show progress while a second action would be unsafe.</summary>
   private void Busy(string message)
   {
      _dialog.PrimaryButtonText = "";
      _dialog.SetMessage(message);
      _dialog.CloseButtonText = "Cancel";
   }



   /// <summary>Replace progress with a final result.</summary>
   private void Finish(string title, string message)
   {
      _downloading = false;
      if(!_lifetime.IsCancellationRequested)
      {
         _dialog.SetHeading(title);
         _dialog.PrimaryButtonText = "";
         _dialog.SetMessage(message);
         _dialog.CloseButtonText = "Done";
      }
   }



   /// <summary>Resolve outstanding decisions when the dialog closes.</summary>
   private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
   {
      _lifetime.Cancel();
      _answer?.TrySetResult(false);
   }



   /// <summary>Withdraw approval and interrupt outstanding work.</summary>
   internal void Cancel()
   {
      _lifetime.Cancel();
      _dialog.Hide();
   }



   /// <summary>Release cancellation resources after the prompt ends.</summary>
   public void Dispose()
   {
      _dialog.PrimaryButtonClick -= OnConfirm;
      _dialog.Closing -= OnClosing;
      _lifetime.Dispose();
   }
}
