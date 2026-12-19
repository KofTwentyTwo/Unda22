/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;
using Microsoft.Extensions.Time.Testing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Verify startup behavior using the isolated player profile.</summary>
public sealed partial class MainWindow
{
   /// <summary>Report each startup scenario only after it completes.</summary>
   private async Task CheckStartupAsync(List<string> results)
   {
      await CheckDeviceNamesAsync();
      results.Add("devices");
      await CheckDismissalAsync(skip: false);
      results.Add("fallback");
      await CheckDismissalAsync(skip: true);
      results.Add("skip");
      await CheckTimedSplashAsync(pending: true);
      results.Add("pending");
      await CheckTimedSplashAsync(pending: false);
      results.Add("pages");
      await CheckDelayedPageAsync();
      results.Add("expired");
   }



   /// <summary>Use the same enlarged labels in both the static and paged checks.</summary>
   private static void EnlargeOverlay(BlueHourOverlay view)
   {
      foreach(TextBlock text in Descendants(view).OfType<TextBlock>())
      {
         text.FontSize *= 2;
      }
   }



   /// <summary>Control both clocks so UI scheduling never decides whether the device query or splash finishes first.</summary>
   private async Task CheckTimedSplashAsync(bool pending)
   {
      ResizeOverlay(340, 360);
      var clock = new FakeTimeProvider();
      var log = new TestActivityLog();
      var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      string[] outputs = ["Desk", "Speakers", "Headset", "HDMI", "USB"];
      string[] inputs = ["Mic", "Line in"];
      Task<AudioDiscovery> scan = AudioDiscovery.ScanAsync(log, async (kind, token) =>
      {
         await release.Task.WaitAsync(token);
         return kind == DeviceClass.AudioRender ? outputs : inputs;
      }, clock);
      int duration = pending ? ShellSettings.MinSplashMilliseconds : ShellSettings.DefaultSplashMilliseconds;
      var info = new PlaybackInfo { SourceRate = 96000 };
      using var view = new BlueHourOverlay(OverlayBuild, duration, () => info, () => true, log, OpenAboutLinkAsync)
      {
         Clock = clock,
         Discovery = scan,
      };
      // Exercise four lines of Nightly metadata locally. Packaged tests always keep the real label.
      if(!pending && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE")))
      {
         ((TextBlock)view.FindName("Build")).Text = "Version 1.0.0-nightly.20261218  ·  Build 3c96f8d18\nPublished 2026-12-18";
      }
      var closed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
      int count = 0;
      view.Dismissed += (_, _) => closed.TrySetResult(++count);
      try
      {
         await StartSplashAsync(view);
         clock.Advance(TimeSpan.FromMilliseconds(pending ? duration - 1 : 1100));
         if(!pending)
         {
            release.SetResult();
            await CheckDevicePagesAsync(view, clock, [.. outputs, .. inputs]);
         }
         await Task.Yield();
         if(count != 0)
         {
            throw new InvalidOperationException("The splash closed before its configured duration.");
         }
         clock.Advance(TimeSpan.FromMilliseconds(1));
         await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
         if(scan.IsCompleted == pending)
         {
            throw new InvalidOperationException("The splash and device scan did not finish independently.");
         }
         release.TrySetResult();
         CheckLoggedDiscovery(view, await scan, log, pending, count);
      }
      finally
      {
         release.TrySetResult();
         PlayerRoot.Children.Remove(view);
      }
   }



   /// <summary>Both device groups reach the log even after the view is gone.</summary>
   private static void CheckLoggedDiscovery(BlueHourOverlay view, AudioDiscovery devices, TestActivityLog log, bool pending, int count)
   {
      if(count != 1 || devices.Inputs?.Length != 2 || devices.Outputs?.Length != 5
         || log.Lines.Count(line => line.Contains(devices.Summary, StringComparison.Ordinal)) != 1)
      {
         throw new InvalidOperationException($"Dismissals {count}, discovery {devices.Summary}, log {string.Join(", ", log.Lines)}.");
      }
      if(pending && Descendants(view).OfType<TextBlock>().Any(text => text.Text is "Desk"))
      {
         throw new InvalidOperationException("Late device discovery changed the dismissed splash.");
      }
   }



   /// <summary>Simulate a busy dispatcher that misses every page interval after the first visible row.</summary>
   private async Task CheckDelayedPageAsync()
   {
      ResizeOverlay(340, 360);
      var clock = new FakeTimeProvider();
      var devices = new AudioDiscovery(["Desk", "Headset"], ["Mic"]);
      using var view = new BlueHourOverlay(OverlayBuild, ShellSettings.MinSplashMilliseconds,
         () => default, () => true, new TestActivityLog(), OpenAboutLinkAsync)
      {
         Clock = clock,
         Discovery = Task.FromResult(devices),
      };
      var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      view.Dismissed += (_, _) => closed.TrySetResult();
      try
      {
         await StartSplashAsync(view);
         var list = (ScrollViewer)view.FindName("Details");
         using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
         clock.Advance(TimeSpan.FromMilliseconds(100));
         while(list.ScrollableHeight <= 0)
         {
            await Task.Delay(16, timeout.Token);
         }
         clock.Advance(TimeSpan.FromMilliseconds(ShellSettings.MinSplashMilliseconds - 100));
         await closed.Task.WaitAsync(timeout.Token);
         await WaitForPresentationAsync(timeout.Token);
         if(list.VerticalOffset != 0)
         {
            throw new InvalidOperationException("A delayed page moved the list after the splash deadline.");
         }
      }
      finally
      {
         PlayerRoot.Children.Remove(view);
      }
   }



   /// <summary>Apply text scaling when the device rows become available, before paging starts.</summary>
   private Task StartSplashAsync(BlueHourOverlay view)
   {
      var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      view.Loaded += (_, _) => loaded.TrySetResult();
      var rows = (StackPanel)view.FindName("Rows");
      rows.SizeChanged += Enlarge;
      Grid.SetRowSpan(view, 2);
      PlayerRoot.Children.Add(view);
      return loaded.Task;

      ///////////////////////////////////////////////////////////////////
      // Scale the complete view once, including newly created labels. //
      ///////////////////////////////////////////////////////////////////
      void Enlarge(object sender, SizeChangedEventArgs args)
      {
         if(rows.Children.Count > 0)
         {
            rows.SizeChanged -= Enlarge;
            EnlargeOverlay(view);
         }
      }
   }



   /// <summary>Use 1.4 seconds of simulated time for seven pages, stopping one millisecond before dismissal.</summary>
   private async Task CheckDevicePagesAsync(BlueHourOverlay view, FakeTimeProvider clock, string[] names)
   {
      var devices = (ScrollViewer)view.FindName("Details");
      var body = (ScrollViewer)view.FindName("ConsoleArea");
      var rows = (StackPanel)devices.Content;
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
      var modules = (TextBlock)view.FindName("Modules");
      while(rows.Children.Count != names.Length || !modules.Text.Contains("Blue Hour visuals", StringComparison.Ordinal))
      {
         await Task.Delay(16, timeout.Token);
      }
      PlayerRoot.UpdateLayout();
      for(int i = 0; i < names.Length; ++i)
      {
         TextBlock title = Descendants(rows).OfType<TextBlock>().Single(item => string.Equals(item.Text, names[i], StringComparison.Ordinal));
         if(title.FontSize != 28)
         {
            throw new InvalidOperationException("The enlarged device name was not measured.");
         }
         while(!IsFullyVisible(title, devices) || !IsFullyVisible(title, body) || !IsFullyVisible(title, view))
         {
            if(timeout.IsCancellationRequested)
            {
               Rect bounds = title.TransformToVisual(body).TransformBounds(new Rect(0, 0, title.ActualWidth, title.ActualHeight));
               throw new InvalidOperationException($"Device row {i} at {bounds} outside the {body.ActualWidth} × {body.ActualHeight} viewport. "
                  + $"Device offset {devices.VerticalOffset} of {devices.ScrollableHeight}, outer offset {body.VerticalOffset} of {body.ScrollableHeight}.");
            }
            await Task.Delay(16);
         }
         if(i == 0 || i == names.Length - 1)
         {
            await WaitForPresentationAsync(timeout.Token);
            using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
            await SaveAsync(image, i == 0 ? "splash-page-first" : "splash-page-last");
         }
         clock.Advance(TimeSpan.FromMilliseconds(i == names.Length - 1 ? 199 : 200));
      }
   }



   /// <summary>Allow the frame containing the newly arranged text to reach the compositor before capturing it.</summary>
   private static async Task WaitForPresentationAsync(CancellationToken token)
   {
      var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      int frames = 0;
      EventHandler<object> rendering = (_, _) =>
      {
         if(++frames >= 2)
         {
            presented.TrySetResult();
         }
      };
      CompositionTarget.Rendering += rendering;
      try
      {
         await presented.Task.WaitAsync(token);
      }
      finally
      {
         CompositionTarget.Rendering -= rendering;
      }
   }



   /// <summary>Include outer scroll clips as well as the list viewport when judging the visible text.</summary>
   private static bool IsFullyVisible(TextBlock label, FrameworkElement parent)
   {
      Rect box = label.TransformToVisual(parent).TransformBounds(new Rect(0, 0, label.ActualWidth, label.ActualHeight));
      return !label.IsTextTrimmed && box.Width > 0 && box.Height > 0 && box.Left >= -1 && box.Top >= -1
         && box.Right <= parent.ActualWidth + 1 && box.Bottom <= parent.ActualHeight + 1;
   }
}
