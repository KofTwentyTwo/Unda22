/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Check the update decision surfaces in a small window.</summary>
public sealed partial class MainWindow
{
   /// <summary>Exercise the real modal at the compact limit without downloading or launching anything.</summary>
   private async Task CheckUpdateConsentAsync(string report)
   {
      ((OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      ResizeOverlay(340, 360);
      await CheckTrayRestoreAsync();
      var offer = new UpdateOffer(1, "1.0.0-nightly.20261218", "", "", "", Guid.Empty, 104857600, "", 0, "");
      var results = new List<string>();
      foreach(string sample in new[] { "download", "restart", "prepared" })
      {
         using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot, Activity);
         UpdateStep step = sample is "download" ? UpdateStep.Download : UpdateStep.Restart;
         Task<bool> interaction = prompt.ShowAsync(async (confirm, _) =>
            await confirm(offer, step) ? UpdateResult.Restarting : UpdateResult.Deferred, prepared: sample is "prepared");
         await Task.Delay(450);
         await InspectDecisionAsync(sample, offer.Version);
         if(await interaction.WaitAsync(TimeSpan.FromSeconds(3)))
         {
            throw new InvalidOperationException("Later approved a restart.");
         }
         results.Add(sample);
      }
      File.WriteAllLines(report, results);
   }



   /// <summary>Restore a hidden player and hold the feed response until the checking UI is usable.</summary>
   private async Task CheckTrayRestoreAsync()
   {
      AppWindow.Hide();
      await Task.Yield();
      int frames = 0;
      void CountFrame(object? sender, object args) => ++frames;
      CompositionTarget.Rendering += CountFrame;
      try
      {
         AppWindow.Show(activateWindow: false);
         using(var dismissed = new UpdatePrompt(PlayerRoot.XamlRoot, Activity))
         {
            Task<bool> canceled = dismissed.ShowAsync((_, _) =>
               throw new InvalidOperationException("A dismissed player started an update check."), restoring: true);
            dismissed.Cancel();
            if(await canceled.WaitAsync(TimeSpan.FromSeconds(3)))
            {
               throw new InvalidOperationException("Dismissal approved an update.");
            }
         }
         frames = 0;
         using var prompt = new UpdatePrompt(PlayerRoot.XamlRoot, Activity);
         var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
         Task<bool> interaction = prompt.ShowAsync(async (_, token) =>
         {
            started.SetResult(frames);
            await Task.Delay(Timeout.Infinite, token);
            return UpdateResult.Current;
         }, restoring: true);
         if(VisualTreeHelper.GetOpenPopupsForXamlRoot(PlayerRoot.XamlRoot).Any(item => item.IsOpen))
         {
            throw new InvalidOperationException("The dialog opened before the player could paint.");
         }
         int beforeCheck = await started.Task.WaitAsync(TimeSpan.FromSeconds(4));
         bool visible = VisualTreeHelper.GetOpenPopupsForXamlRoot(PlayerRoot.XamlRoot).Any(item =>
            item.IsOpen && Descendants(item.Child).OfType<Button>().Any(button =>
               button.Content is "Cancel" && button.IsEnabled && button.ActualWidth > 0));
         prompt.Cancel();
         if(await interaction.WaitAsync(TimeSpan.FromSeconds(3)) || beforeCheck < 2 || !visible)
         {
            throw new InvalidOperationException($"Tray restore started checking after {beforeCheck} frames. Cancel visible: {visible}.");
         }
      }
      finally
      {
         CompositionTarget.Rendering -= CountFrame;
      }
   }



   /// <summary>Inspect the available actions before responding.</summary>
   private async Task InspectDecisionAsync(string sample, string version)
   {
      Popup popup = VisualTreeHelper.GetOpenPopupsForXamlRoot(PlayerRoot.XamlRoot).Single(item =>
         item.IsOpen && Descendants(item.Child).OfType<Button>().Any(button => button.Content is "Later"));
      FrameworkElement[] elements = [.. Descendants(popup.Child)];
      Button later = elements.OfType<Button>().Single(button => button.Content is "Later");
      Button action = elements.OfType<Button>().Single(button => button.Content is "Download" or "Restart and install");
      ScrollViewer reading = elements.OfType<ScrollViewer>().Single(scroll => AutomationProperties.GetAutomationId(scroll) is "UpdateDetails");
      var body = (StackPanel)reading.Content;
      var heading = (TextBlock)body.Children[0];
      string title = $"Unda22 {version}";
      foreach(bool large in new[] { false, true })
      {
         if(large)
         {
            foreach(TextBlock label in elements.OfType<TextBlock>())
            {
               label.FontSize *= 2;
            }
            popup.Child.UpdateLayout();
         }
         if(!action.Focus(FocusState.Keyboard) || !later.Focus(FocusState.Keyboard))
         {
            throw new InvalidOperationException("Both update actions must accept keyboard focus.");
         }
         await CaptureDecisionAsync($"update-{sample}-{(large ? "large" : "compact")}");
         if(!string.Equals(heading.Text, title, StringComparison.Ordinal) || heading.IsTextTrimmed || heading.MaxLines != 0 ||
            heading.TextWrapping != TextWrapping.Wrap || reading.HorizontalOffset != 0 || reading.VerticalOffset != 0)
         {
            throw new InvalidOperationException("The update must open at the complete version heading.");
         }
         foreach(Button choice in new[] { action, later })
         {
            TextBlock label = Descendants(choice).OfType<TextBlock>().Single();
            double available = choice.ActualWidth - choice.Padding.Left - choice.Padding.Right;
            if(label.IsTextTrimmed || label.ActualWidth > available + 1 || label.ActualHeight > choice.ActualHeight ||
               (choice == action && label.TextWrapping != TextWrapping.Wrap) ||
               !string.Equals(FrameworkElementAutomationPeer.CreatePeerForElement(choice).GetName(), label.Text, StringComparison.Ordinal))
            {
               throw new InvalidOperationException($"Clipped {label.Text} in {sample} at {label.FontSize}.");
            }
         }
      }

      string end = sample switch
      {
         "download" => "choose to restart.",
         "restart" => "saves your player settings.",
         _ => "install when you quit.",
      };
      if(!reading.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException("The update details must accept keyboard focus.");
      }
      await CheckReadingScrollAsync(reading, body, $"update-{sample}-end", end);
      if(!later.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException("Later must remain reachable after reading the whole decision.");
      }
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(later);
      ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
   }



   /// <summary>Capture the current choice without advancing the prompt.</summary>
   private async Task CaptureDecisionAsync(string name)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
      await WaitForPresentationAsync(timeout.Token);
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, name);
   }
}
