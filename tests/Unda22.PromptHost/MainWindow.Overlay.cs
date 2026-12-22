/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using System.Reflection;
using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Exercise startup and About in the private window.</summary>
public sealed partial class MainWindow
{
   /// <summary>Read the extracted player identity without starting the single-instance application.</summary>
   private static PlayerBuild OverlayBuild { get; } = new(Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE") is { Length: > 0 } run
      ? Assembly.LoadFrom(Path.Combine(run, "portable", "current", "Unda22.dll"))
      : typeof(MainWindow).Assembly);



   /// <summary>Record the credit destinations selected by the fixture.</summary>
   private readonly List<string> _aboutLinks = [];



   /// <summary>Capture requests locally. Only the creator profile simulates a successful browser launch.</summary>
   private Task OpenAboutLinkAsync(Uri address) => OpenLinkAsync(address, uri =>
   {
      _aboutLinks.Add(uri.AbsoluteUri);
      return Task.FromResult(uri.AbsolutePath is "/about");
   });



   /// <summary>Keep startup timing and accessibility checks in the same build as the rendered identity.</summary>
   private async Task CheckOverlayAsync(string report)
   {
      ((Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      Viewport.Visibility = Visibility.Collapsed;
      if(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Unda22.Graphics.dll")))
      {
         await CheckMissingRendererAsync();
         File.WriteAllText(report, "no graphics");
         return;
      }
      var results = new List<string>();
      foreach(bool about in new[] { false, true })
      {
         var info = new PlaybackInfo { SourceRate = 96000 };
         using var view = new BlueHourOverlay(OverlayBuild, about ? 0 : 30000,
            () => info, () => true, NullActivityLog.Instance, OpenAboutLinkAsync)
         {
            Discovery = AudioDiscovery.ScanAsync(NullActivityLog.Instance, (kind, _) => Task.FromResult(kind == DeviceClass.AudioRender
               ? new[] { "Studio headphones  ·  Default", "USB audio interface", "Display audio" }
               : new[] { "Desktop microphone" })),
         };
         bool closed = false;
         view.Dismissed += (_, _) => closed = true;
         Grid.SetRowSpan(view, 2);
         PlayerRoot.Children.Add(view);
         await Task.Delay(650);
         foreach((int w, int h) in new[] { (560, 470), (340, 360), (913, 992), (1600, 520) })
         {
            ResizeOverlay(w, h);
            await Task.Delay(420);
            await CheckViewAsync(view, about, w, h);
         }
         results.Add(ReadIdentity(view, about));
         await CheckEnlargedAsync(view, about);
         Button button = Descendants(view).OfType<Button>().Single(item => item.Flyout is null);
         var peer = new ButtonAutomationPeer(button);
         ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
         await Task.Delay(60);
         if(!closed)
         {
            throw new InvalidOperationException("The overlay did not close.");
         }
         PlayerRoot.Children.Remove(view);
      }
      await CheckStartupAsync(results);
      File.WriteAllLines(report, results);
   }



   /// <summary>Report the rendered labels independently of the metadata that supplied them.</summary>
   private static string ReadIdentity(BlueHourOverlay view, bool about)
   {
      ////////////////////////////////////////////////////////
      // Find the visible caption for the current scenario. //
      ////////////////////////////////////////////////////////
      TextBlock Label(string id) => Descendants(view).OfType<TextBlock>()
         .Single(item => string.Equals(AutomationProperties.GetAutomationId(item), id, StringComparison.Ordinal));
      string title = about ? Label("StartupStage").Text : "Splash";
      return title + " | " + Label("AboutVersionText").Text.ReplaceLineEndings(" | ");
   }



   /// <summary>Change the available space without resizing the desktop.</summary>
   private void ResizeOverlay(int width, int height)
   {
      PlayerRoot.Width = width;
      PlayerRoot.Height = height;
      double scale = PlayerRoot.XamlRoot.RasterizationScale;
      AppWindow.ResizeClient(new Windows.Graphics.SizeInt32((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)));
      PlayerRoot.UpdateLayout();
   }



   /// <summary>Keep the release identity and dismissal reachable at the compact limit with double text.</summary>
   private async Task CheckEnlargedAsync(BlueHourOverlay view, bool about)
   {
      ResizeOverlay(340, 360);
      await Task.Delay(220);
      EnlargeOverlay(view);
      PlayerRoot.UpdateLayout();
      await Task.Delay(300);
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, about ? "about-large" : "splash-large");
      var outside = new List<string>();
      int found = 0;
      ScrollViewer body = Descendants(view).OfType<ScrollViewer>().Single(item => item.Name is "ConsoleArea");
      double end = body.TransformToVisual(view).TransformPoint(new Point(0, body.ActualHeight)).Y;
      foreach(FrameworkElement item in Descendants(view))
      {
         string id = AutomationProperties.GetAutomationId(item);
         if(id is not ("AboutVersionText" or "SkipSplash" or "CloseAbout" or "StartupStage") && !(about && id is "AboutCreator"))
         {
            continue;
         }
         ++found;
         Rect box = item.TransformToVisual(view).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
         if(box.Width <= 0 || box.Height <= 0 || box.Left < -1 || box.Top < -1 || box.Right > 341 || box.Bottom > 361 ||
            (id is "StartupStage" or "AboutCreator" && box.Bottom > end + 1) || item is TextBlock { IsTextTrimmed: true })
         {
            outside.Add($"{id} {box}");
         }
      }
      if(found != (about ? 4 : 3) || outside.Count != 0)
      {
         throw new InvalidOperationException("Compact identity outside the window: " + string.Join(", ", outside));
      }
      if(about)
      {
         await CheckLinksAsync(view, "about-large-links");
      }
      else if(Descendants(view).OfType<TextBlock>().Any(item => item.Text is "IN" or "OUT" && item.IsTextTrimmed))
      {
         throw new InvalidOperationException("A device role was cut off.");
      }
   }



   /// <summary>Invoke the real text links through their peers without using a browser or desktop input.</summary>
   private async Task CheckCreatorLinksAsync(BlueHourOverlay view)
   {
      TextBlock credit = Descendants(view).OfType<TextBlock>().Single(text => text.Name is "Creator");
      Hyperlink[] inline = [.. credit.Inlines.OfType<Hyperlink>()];
      if(_aboutLinks.Count != 0 || inline.Length != 2 || inline.Any(link => !link.IsTabStop || link.NavigateUri is not null))
      {
         throw new InvalidOperationException("About must start offline with two focusable creator links.");
      }
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(credit);
      AutomationPeer[] links = [.. peer.GetChildren().Where(child => child.GetAutomationControlType() == AutomationControlType.Hyperlink)];
      if(!links.Select(item => item.GetName()).SequenceEqual(["James Maes", "KofTwentyTwo"], StringComparer.Ordinal))
      {
         throw new InvalidOperationException("Expected two named creator links.");
      }
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
      for(int i = 0; i < links.Length; ++i)
      {
         ((IInvokeProvider)links[i].GetPattern(PatternInterface.Invoke)).Invoke();
         while(_aboutLinks.Count <= i)
         {
            await Task.Delay(16, timeout.Token);
         }
      }
      await CheckAddressAsync("https://kof22.com/");
   }



   /// <summary>Verify the destination exposed by a credit.</summary>
   private async Task CheckAddressAsync(string address)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
      while(_helpDialog is not { IsLoaded: true })
      {
         await Task.Delay(16, timeout.Token);
      }
      if(_helpDialog.Content is not TextBlock { IsTextSelectionEnabled: true, IsTextTrimmed: false } text ||
         !string.Equals(text.Text, address, StringComparison.Ordinal))
      {
         throw new InvalidOperationException($"Missing copyable address for {address}.");
      }
      DismissHelp();
      while(_helpDialog is not null)
      {
         await Task.Delay(16, timeout.Token);
      }
   }



   /// <summary>Check credit actions independently of navigation.</summary>
   private async Task CheckLinksAsync(BlueHourOverlay view, string capture)
   {
      await CheckCreatorLinksAsync(view);
      ScrollViewer body = Descendants(view).OfType<ScrollViewer>().Single(item => item.Name is "ConsoleArea");
      body.ChangeView(null, body.ScrollableHeight, null, disableAnimation: true);
      await Task.Delay(180);
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, capture);
      HyperlinkButton project = Descendants(view).OfType<HyperlinkButton>().Single();
      Button credits = Descendants(view).OfType<Button>().Single(item => item.Flyout is Flyout);
      foreach(Control action in new Control[] { project, credits })
      {
         Rect box = action.TransformToVisual(body).TransformBounds(new Rect(0, 0, action.ActualWidth, action.ActualHeight));
         if(box.Left < -1 || box.Right > body.ActualWidth + 1 || box.Top < -1 || box.Bottom > body.ActualHeight + 1 ||
            !action.IsEnabled || Descendants(action).OfType<TextBlock>().Any(text => text.IsTextTrimmed))
         {
            throw new InvalidOperationException($"Inaccessible About link {box} in {body.ActualWidth} x {body.ActualHeight}.");
         }
      }
      await CheckCreditsAsync(credits, capture);
      const string Repository = "https://git.kof22.com/KofTwentyTwo/Unda22";
      if(project.NavigateUri is not null || !project.Focus(FocusState.Keyboard))
      {
         throw new InvalidOperationException("Project must use the player launcher and accept keyboard focus.");
      }
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(project);
      ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
      await CheckAddressAsync(Repository);
      if(!_aboutLinks.SequenceEqual(["https://kof22.com/about", "https://kof22.com/", Repository], StringComparer.Ordinal))
      {
         throw new InvalidOperationException("Unexpected About navigation.");
      }
   }



   /// <summary>Read the actual licenses through a compact flyout, including its last component.</summary>
   private async Task CheckCreditsAsync(Button credits, string capture)
   {
      var flyout = (Flyout)credits.Flyout;
      var scroll = (ScrollViewer)flyout.Content;
      await SetFlyoutOpenAsync(credits, flyout, true);
      var body = (StackPanel)scroll.Content;
      // Opened precedes the first composed frame when Windows animates the popup.
      await Task.Delay(250);
      VerifyCreditBounds(scroll);
      using SoftwareBitmap normal = await WindowFrame.ReadAsync(this);
      await SaveAsync(normal, capture + "-licenses-standard");
      foreach(TextBlock label in body.Children.OfType<TextBlock>())
      {
         label.FontSize *= 2;
      }
      await Task.Delay(180);
      using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
      await SaveAsync(image, capture + "-licenses");
      VerifyCreditBounds(scroll);
      await CheckReadingScrollAsync(scroll, body, capture + "-licenses-end", "Vortice.Windows");
      await SetFlyoutOpenAsync(credits, flyout, false);
      if(!ReferenceEquals(FocusManager.GetFocusedElement(credits.XamlRoot), credits))
      {
         throw new InvalidOperationException("Focus did not return to Credits and licenses.");
      }
   }



   /// <summary>A correctly sized popup can still clip its inner viewport if the presenter scrolls.</summary>
   private static void VerifyCreditBounds(ScrollViewer scroll)
   {
      FlyoutPresenter host = GetFlyoutPresenter(scroll);
      Point origin = host.TransformToVisual(null).TransformPoint(default);
      if(origin.X < 4 || origin.Y < 4 || origin.X + host.ActualWidth > host.XamlRoot.Size.Width - 4 ||
         origin.Y + host.ActualHeight > host.XamlRoot.Size.Height - 4)
      {
         throw new InvalidOperationException($"Credits at {origin} measure {host.ActualWidth} × {host.ActualHeight} in {host.XamlRoot.Size}.");
      }
      if(Descendants(host).OfType<ScrollViewer>().Any(viewer => viewer.ScrollableWidth > 1 ||
         (!ReferenceEquals(viewer, scroll) && viewer.ScrollableHeight > 1)))
      {
         throw new InvalidOperationException("Credits must fit the presenter with one vertical scroll region.");
      }
   }



   /// <summary>Exercise long and missing endpoint descriptions.</summary>
   private static async Task CheckDeviceNamesAsync()
   {
      var log = new TestActivityLog();
      AudioDiscovery scan = await AudioDiscovery.ScanAsync(log);
      if(scan.Outputs is null || scan.Inputs is null || scan.Outputs.Concat(scan.Inputs).Any(string.IsNullOrWhiteSpace))
      {
         throw new InvalidOperationException("Unexpected endpoint discovery result.");
      }
      if(log.Lines.Count(line => line.StartsWith("Startup · Output ", StringComparison.Ordinal)) != scan.Outputs.Length ||
         log.Lines.Count(line => line.StartsWith("Startup · Input ", StringComparison.Ordinal)) != scan.Inputs.Length ||
         !log.Lines.Last().Contains(scan.Summary, StringComparison.Ordinal))
      {
         throw new InvalidOperationException("Missing device details in the local activity log.");
      }
      byte[] pcm = Convert.FromHexString("FEFF02000077010000B80B000800200016001800030000000100000000001000800000AA00389B71");
      if(AudioDiscovery.DescribeFormat(pcm) is not "Configured 96000 Hz, 2 ch, 32-bit PCM (24 valid)" ||
         AudioDiscovery.DescribeFormat(pcm.AsSpan(0, 22)) is not "Configured format unavailable" ||
         AudioDiscovery.DescribeFormat([]) is not "Configured format unavailable" ||
         AudioDiscovery.SafeName("USB\r\nMic\u2028Test") is not "USB  Mic Test" || AudioDiscovery.SafeName("  ") is not "Unnamed device")
      {
         throw new InvalidOperationException("Invalid endpoint format or unsafe device label.");
      }
   }



   /// <summary>Keep the overlay usable without a working renderer.</summary>
   private async Task CheckMissingRendererAsync()
   {
      ResizeOverlay(560, 470);
      using var view = new BlueHourOverlay(OverlayBuild, 2000, () => default, () => true, NullActivityLog.Instance, OpenAboutLinkAsync)
      {
         Discovery = Task.FromResult(new AudioDiscovery([], [])),
      };
      Grid.SetRowSpan(view, 2);
      PlayerRoot.Children.Add(view);
      await Task.Delay(350);
      if(!Descendants(view).OfType<TextBlock>().Any(label => label.Text.Contains("Visuals unavailable", StringComparison.Ordinal)))
      {
         throw new InvalidOperationException("Missing graphics must leave usable startup controls.");
      }
      view.Dispose();
      PlayerRoot.Children.Remove(view);

      using var about = new BlueHourOverlay(OverlayBuild, 0, () => default, () => true, NullActivityLog.Instance, OpenAboutLinkAsync);
      Grid.SetRowSpan(about, 2);
      PlayerRoot.Children.Add(about);
      await Task.Delay(350);
      if(Descendants(about).OfType<SwapChainPanel>().Single().Visibility != Visibility.Collapsed ||
         !ReadIdentity(about, true).EndsWith(OverlayBuild.Label.ReplaceLineEndings(" | "), StringComparison.Ordinal) ||
         !Descendants(about).OfType<TextBlock>().Any(label => label.Text is "Created by James Maes  ·  KofTwentyTwo"))
      {
         throw new InvalidOperationException("Missing graphics must preserve the About credits and build.");
      }
      await CheckLinksAsync(about, "about-no-graphics");
      about.Dispose();
      PlayerRoot.Children.Remove(about);
   }



   /// <summary>Verify dismissal releases the overlay and restores the player.</summary>
   private async Task CheckDismissalAsync(bool skip)
   {
      var pending = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var view = new BlueHourOverlay(OverlayBuild, 1000, () => default, () => true, NullActivityLog.Instance, OpenAboutLinkAsync)
      {
         Discovery = AudioDiscovery.ScanAsync(NullActivityLog.Instance, (kind, _) => skip ? pending.Task :
            kind == DeviceClass.AudioRender ? Task.FromResult(Array.Empty<string>()) : throw new UnauthorizedAccessException()),
      };
      int closed = 0;
      view.Dismissed += (_, _) => ++closed;
      Grid.SetRowSpan(view, 2);
      PlayerRoot.Children.Add(view);
      await Task.Delay(420);
      if(skip)
      {
         view.Dispose();
         pending.SetResult(["Late device"]);
         await Task.Delay(50);
      }
      else
      {
         string[] labels = [.. Descendants(view).OfType<TextBlock>().Select(text => text.Text)];
         if(!labels.Contains("No devices found", StringComparer.Ordinal) || !labels.Contains("Discovery unavailable", StringComparer.Ordinal))
         {
            throw new InvalidOperationException("Device errors must not prevent the player from starting.");
         }
         await Task.Delay(800);
      }
      if(closed != 1)
      {
         throw new InvalidOperationException("Splash did not finish exactly once.");
      }
      PlayerRoot.Children.Remove(view);
   }



   /// <summary>Require the resized eclipse in composed pixels before checking the overlay controls.</summary>
   private async Task CheckViewAsync(BlueHourOverlay view, bool about, int w, int h)
   {
      string name = about ? "about" : "splash";
      SwapChainPanel panel = Descendants(view).OfType<SwapChainPanel>().Single();
      await CheckFrameAsync($"{name}-{w}x{h}", WindowFrame.Bounds(this, panel), pixels => pixels.RequireBlueHour());
      if(w == 560 && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
      {
         long start = Graphics.BlueHour.Presentations;
         await Task.Delay(350);
         if(Graphics.BlueHour.Presentations <= start + 1)
         {
            throw new InvalidOperationException($"The {name} eclipse stopped drawing.");
         }
      }
      Button button = Descendants(view).OfType<Button>().Single(item => item.Flyout is null);
      Rect box = button.TransformToVisual(view).TransformBounds(new Rect(0, 0, button.ActualWidth, button.ActualHeight));
      if(box.Left < 0 || box.Top < 0 || box.Right > w + 1 || box.Bottom > h + 1)
      {
         throw new InvalidOperationException($"Dismiss button outside {w}x{h}.");
      }
      string[] labels = [.. Descendants(view).OfType<TextBlock>().Select(text => text.Text)];
      if(about)
      {
         TextBlock byline = Descendants(view).OfType<TextBlock>().Single(text => text.Text is "Created by James Maes  ·  KofTwentyTwo");
         Rect credit = byline.TransformToVisual(view).TransformBounds(new Rect(0, 0, byline.ActualWidth, byline.ActualHeight));
         if(credit.Width <= 0 || credit.Height <= 0 || credit.Left < 0 || credit.Top < 0 || credit.Right > w + 1 || credit.Bottom > h + 1
            || byline.IsTextTrimmed || byline.Visibility != Visibility.Visible)
         {
            throw new InvalidOperationException($"Author credit not fully visible at {w}x{h}.");
         }
         Button credits = Descendants(view).OfType<Button>().Single(link => link.Flyout is Flyout);
         var dialog = (Flyout)credits.Flyout;
         if(!Descendants(((ScrollViewer)dialog.Content).Content as StackPanel ?? throw new InvalidOperationException())
            .OfType<TextBlock>().Any(label => label.Text.Contains("KofTwentyTwo AppKit", StringComparison.Ordinal)))
         {
            throw new InvalidOperationException("Missing license information.");
         }
      }
      else if(!labels.Contains("Desktop microphone", StringComparer.Ordinal) || !labels.Contains("Display audio", StringComparer.Ordinal))
      {
         throw new InvalidOperationException($"Missing {name} content.");
      }
   }
}
