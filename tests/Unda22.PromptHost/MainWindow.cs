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
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Measure the linked player markup in an isolated WinUI process, without an audio session or system changes.</summary>
public sealed partial class MainWindow : Window, IDisposable
{
   /// <summary>Control the submitted state without an audio device.</summary>
   private readonly LayoutSample _sample = new();



   /// <summary>Keep the requested scenario and dimensions together.</summary>
   private readonly string[] _args = Environment.GetCommandLineArgs();



   /// <summary>Measure the shipping window without changing desktop settings.</summary>
   public MainWindow()
   {
      // Use the single-use report file for the preferences round trip before writing the final result.
      _store = new(_args[3], PlayerJsonContext.Default.PlayerSettings);
      if(_args[^1] is "audio")
      {
         Model = new PlayerViewModel(seed: 22, volume: 0, sourceRate: 96000);
      }
      else
      {
         Model = new PlayerViewModel(() => _sample, 100);
         Model.Play();
      }
      InitializeComponent();
      ModeButton.Flyout = PlayerMenu.Listening(Model);
      if(_args[^1] is "staged")
      {
         ExplainPlayer();
         _trayMenu = new PlayerTrayMenu("Unda22 Nightly", Model,
            static () => throw new InvalidOperationException("The update menu invoked Open."), Quit);
      }
      Bindings.Update();
      ObserveLayout();
      PlayerRoot.Width = int.Parse(_args[1], System.Globalization.CultureInfo.InvariantCulture);
      PlayerRoot.Height = PlayerRoot.Width switch { < 440 => 340, < 900 => 460, < 1800 => 720, _ => 864 };
      if(_args[^1] is "audio")
      {
         PlayerRoot.RequestedTheme = PlayerRoot.Width < 440 ? ElementTheme.Light : ElementTheme.Dark;
      }
      AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(1024, 900));
      PlayerRoot.Loaded += Measure;
   }



   /// <summary>Release the sample endpoint through its owning view model.</summary>
   public void Dispose() => Model.Dispose();



   /// <summary>Use the player’s real bindings, direction labels and note notifications.</summary>
   public PlayerViewModel Model { get; }



   /// <summary>Enlarge rendered text, including the button templates, after normal layout has been applied.</summary>
   private async void Measure(object sender, RoutedEventArgs args)
   {
      PlayerRoot.Loaded -= Measure;
      string report = _args[3];
      try
      {
         var bitmap = new RenderTargetBitmap();
         await bitmap.RenderAsync(PlayerRoot);
         if(_args[^1] is not "layout")
         {
            await CheckScenarioAsync(bitmap, report);
            return;
         }
         double scale = int.Parse(_args[2], System.Globalization.CultureInfo.InvariantCulture) / 100.0;
         _sample.Snapshot = _sample.Snapshot with { Mode = PhraseRequest.ModeLessMelody, PendingMode = PhraseRequest.ModeDeepFocus };
         Model.Refresh();
         foreach(TextBlock text in Descendants(Surface).OfType<TextBlock>())
         {
            if(VisualTreeHelper.GetParent(text) is not FontIcon)
            {
               text.FontSize *= scale;
            }
         }
         PlayerRoot.UpdateLayout();
         await bitmap.RenderAsync(PlayerRoot);
         await CaptureAsync(bitmap, "top");
         IEnumerable<string> elements = CheckLayout();
         ScrollViewer viewport = Descendants(PlayerRoot).OfType<ScrollViewer>().First();
         if(viewport.ScrollableHeight > 0)
         {
            viewport.ChangeView(null, viewport.ScrollableHeight, null, disableAnimation: true);
            PlayerRoot.UpdateLayout();
            await bitmap.RenderAsync(PlayerRoot);
            await CaptureAsync(bitmap, "end");
         }
         Rect bottom = QuitButton.TransformToVisual(viewport).TransformBounds(new Rect(0, 0, QuitButton.ActualWidth, QuitButton.ActualHeight));
         if(bottom.Top < 0 || bottom.Bottom > viewport.ActualHeight + 1 ||
            Deck.TransformToVisual(viewport).TransformPoint(new Point(0, 0)).Y < 0)
         {
            throw new InvalidOperationException($"Deck or Quit outside the final viewport. Quit {bottom}, height {viewport.ActualHeight}.");
         }
         await CheckVolumeAsync(bitmap);
         await CheckArtworkAsync(bitmap, scale);
         await CheckOutputAsync(bitmap, scale);
         await CheckNotesAsync(bitmap);
         File.WriteAllLines(report, elements);
      }
      catch(Exception error)
      {
         File.WriteAllText(report, error.ToString());
         Environment.ExitCode = 1;
      }
      finally
      {
         if(!_closed)
         {
            Dispose();
            Close();
         }
      }
   }



   /// <summary>Measure a specific player surface without starting the interactive application.</summary>
   private async Task CheckScenarioAsync(RenderTargetBitmap bitmap, string report)
   {
      switch(_args[^1])
      {
         case "picker":
            await CheckFlyoutAsync(report);
            break;
         case "consent":
            await CheckUpdateConsentAsync(report);
            break;
         case "staged" or "downloading":
            await CheckShutdownAsync(report, _args[^1] is "staged");
            break;
         case "composition":
            await CheckCompositionAsync(report);
            break;
         case "preferences":
            await CheckSaveRecoveryAsync(report);
            break;
         case "help":
            await CheckHelpAsync(report);
            break;
         case "hover" or "drag":
            await CheckPointerAsync(report, drag: _args[^1] is "drag");
            break;
         case "overlay":
            await CheckOverlayAsync(report);
            break;
         case "audio":
            CheckLayout();
            await CaptureAsync(bitmap, Model.Snapshot.SourceRate == 0 ? "recovery" : "ready");
            Button mute = Gain.Children.OfType<Button>().Single();
            Control[] actions = [Transport, mute, VolumeSlider, StayButton, MoveButton, VisualsButton, SettingsButton, QuitButton];
            File.WriteAllLines(report, [Feedback.Text, QualityLabel.Text, NotesPanel.Visibility.ToString(),
               .. actions.Where(control => control.IsEnabled).Select(control => AutomationProperties.GetAutomationId(control))]);
            break;
         case "resize":
            await CheckMiniAsync();
            await CheckPickerAsync(bitmap);
            await ResizeAsync(bitmap);
            File.WriteAllLines(report, CheckLayout());
            break;
         default:
            throw new InvalidOperationException("Unknown layout scenario.");
      }
   }



   /// <summary>Measure both tray themes and exercise the shared transport without foreground activation.</summary>
   private async Task CheckMiniAsync()
   {
      PlaybackInfo previous = _sample.Snapshot;
      _sample.Snapshot = previous with { Position = 90061UL * 96000, Pending = PhraseRequest.None };
      Model.Refresh();
      var mini = new MiniPlayer(Model, () => throw new InvalidOperationException("Unexpected full player activation."));
      try
      {
         ExplainPlayer();
         await mini.CheckDeckAsync(CaptureAsync, CheckDirectionHelp);
      }
      finally
      {
         mini.Retire();
         _sample.Snapshot = previous;
         Model.Refresh();
      }
   }



   /// <summary>Use the real chooser and automation peer without switching a physical display.</summary>
   private async Task CheckPickerAsync(RenderTargetBitmap bitmap)
   {
      DisplayArea[] displays = VisualPicker.ConnectedDisplays();
      PlayerScene? style = null;
      DisplayArea? area = null;
      int changes = 0;
      await Choose("VisualBlueHour", 1, PlayerScene.BlueHour, 1);
      await Choose("VisualSpectrum", null, PlayerScene.Spectrum, 1);
      await Choose(null, 0, PlayerScene.Spectrum, 0);
      await Choose("VisualStereoVu", null, PlayerScene.StereoVu, 0);
      await Choose("VisualOff", null, null, 0);

      ////////////////////////////////////////////////////////
      // Route a simulated scene choice through the player. //
      ////////////////////////////////////////////////////////
      async Task Choose(string? id, int? select, PlayerScene? expected, int destination)
      {
         int before = changes;
         StackPanel list = VisualPicker.Options(style, area, displays, (scene, display) => (style, area, changes) = (scene, display, changes + 1));
         var presenter = new Border
         {
            Background = PlayerRoot.Background,
            Child = list,
            Padding = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
         };
         Grid.SetRow(presenter, 1);
         PlayerRoot.Children.Add(presenter);
         await bitmap.RenderAsync(presenter);
         await CaptureAsync(bitmap, $"chooser-{before}");
         ComboBox location = list.Children.OfType<ComboBox>().Single();
         Button[] options = [.. list.Children.OfType<Button>()];
         Button active = options.Single(button => AutomationProperties.GetItemStatus(button) is "Selected");
         if(options.Length != 4 || location.Items.Count != displays.Length + 1 || location.SelectedIndex != (area is null ? 0 : 1) ||
            !string.Equals(AutomationProperties.GetName(active), style?.Label() ?? "Off", StringComparison.Ordinal))
         {
            throw new InvalidOperationException("The two independent selections do not match the active presentation.");
         }
         if(select is { } index)
         {
            location.SelectedIndex = index;
         }
         if(id is not null)
         {
            Button button = options.Single(option => string.Equals(AutomationProperties.GetAutomationId(option), id, StringComparison.Ordinal));
            var peer = new ButtonAutomationPeer(button);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
            await bitmap.RenderAsync(list);
         }
         if(changes != before + 1 || style != expected || area?.DisplayId.Value != (destination == 0 ? null : displays[0].DisplayId.Value))
         {
            throw new InvalidOperationException($"Unexpected picker transition to {style} after {id}.");
         }
         PlayerRoot.Children.Remove(presenter);
      }
   }



   /// <summary>Exercise both directions through layout changes and prove the whole deck is in the viewport.</summary>
   private async Task ResizeAsync(RenderTargetBitmap bitmap)
   {
      (int Width, int Height)[] examples = [(784, 878), (2220, 690), (913, 992), (560, 470), (320, 340),
         (340, 360), (342, 1320), (540, 452), (920, 360), (1280, 720), (1920, 1080), (1080, 1920),
         (2560, 1080), (3440, 1440), (3840, 2160), (2160, 3840), (480, 480), (900, 900)];
      int[] widths = [320, 340, 359, 360, 365, 380, 389, 390, 440, 459, 460, 487, 488, 489, 490, 540, 560, 640, 720, 759, 760, 800, 919, 920, 921, 1024, 1600, 2400];
      int[] heights = [340, 360, 379, 380, 382, 399, 400, 419, 420, 432, 441, 442, 450, 470, 520, 559, 560, 599, 600, 610, 640, 720, 740, 900, 1440];
      IEnumerable<(int Width, int Height)> sizes = from h in heights from w in widths select (Width: w, Height: h);
      var failures = new List<string>();
      foreach(bool embedded in new[] { true, false })
      {
         PlayerRoot.RequestedTheme = embedded ? ElementTheme.Light : ElementTheme.Dark;
         Artwork.Child = embedded ? new SwapChainPanel { IsHitTestVisible = false } : null;
         Artwork.Visibility = embedded ? Visibility.Visible : Visibility.Collapsed;
         ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
         foreach((int w, int h) in examples.Concat(embedded ? sizes : sizes.Reverse()))
         {
            PlayerRoot.Width = w;
            PlayerRoot.Height = h;
            PlayerRoot.UpdateLayout();
            if(examples.Contains((w, h)))
            {
               await bitmap.RenderAsync(PlayerRoot);
               await CaptureAsync(bitmap, $"{w}x{h}-{embedded}");
            }
            CheckSpacing(w, h, embedded, failures);
            foreach(FrameworkElement item in new FrameworkElement[] { Artwork, Identity, NotesPanel, Controls, QuitButton })
            {
               if(item.Visibility != Visibility.Visible)
               {
                  continue;
               }
               Rect bounds = item.TransformToVisual(PlayerRoot).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
               if(bounds.Left < -1 || bounds.Right > w + 1 || bounds.Top < DragRegion.ActualHeight - 1 || bounds.Bottom > h + 1 ||
                  (item == Artwork && (bounds.Width < 220 || bounds.Height < 90)) || Viewport.ScrollableHeight > 1)
               {
                  failures.Add($"At {w}x{h} embedded {embedded}, {item.Name} {bounds}, scroll {Viewport.ScrollableHeight}.");
                  break;
               }
            }
         }
      }
      _settings.ShowNotes = false;
      ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
      PlayerRoot.UpdateLayout();
      if(NotesPanel.Visibility != Visibility.Collapsed)
      {
         throw new InvalidOperationException("Resize restored disabled notes.");
      }
      if(failures.Count != 0)
      {
         throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
      }
   }



   /// <summary>Verify adjacent controls retain enough separation.</summary>
   private void CheckSpacing(int w, int h, bool embedded, List<string> failures)
   {
      CheckLayout();
      double gap = Deck.TransformToVisual(Options).TransformPoint(new Point(0, 0)).Y - Options.ActualHeight;
      if(gap < 3.5)
      {
         failures.Add($"At {w}x{h} embedded {embedded}, only {gap} pixels separate the actions and transport.");
      }
      if(embedded && w < 460 && h >= 1200 && Artwork.ActualHeight < Artwork.ActualWidth)
      {
         failures.Add($"At {w}x{h}, the tall player still constrains the visual to a short landscape strip.");
      }
      if(Artwork.Child is SwapChainPanel panel &&
         (Math.Abs(panel.ActualWidth - Artwork.ActualWidth) > 1 || Math.Abs(panel.ActualHeight - Artwork.ActualHeight) > 1 ||
         panel.CompositionScaleX <= 0 || panel.CompositionScaleY <= 0))
      {
         throw new InvalidOperationException($"At {w}x{h}, the composition panel did not follow the artwork.");
      }
   }



   /// <summary>Exercise the actual embedded panel layout without starting a device or a second player.</summary>
   private async Task CheckArtworkAsync(RenderTargetBitmap bitmap, double scale)
   {
      Artwork.Visibility = Visibility.Visible;
      ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
      Heading.FontSize *= scale;
      Viewport.ChangeView(null, 0, null, disableAnimation: true);
      PlayerRoot.UpdateLayout();
      await bitmap.RenderAsync(PlayerRoot);
      await CaptureAsync(bitmap, "embedded");
      CheckLayout();
      Rect panel = Artwork.TransformToVisual(Surface).TransformBounds(new Rect(0, 0, Artwork.ActualWidth, Artwork.ActualHeight));
      Rect deck = Deck.TransformToVisual(Surface).TransformBounds(new Rect(0, 0, Deck.ActualWidth, Deck.ActualHeight));
      if(panel.Width < 220 || panel.Height < 90 || (Grid.GetColumn(Details) == 1 ? panel.Right > deck.Left : panel.Bottom > deck.Top))
      {
         throw new InvalidOperationException($"Visual {panel} does not fit beside the controls {deck}.");
      }
      Viewport.ChangeView(null, Viewport.ScrollableHeight, null, disableAnimation: true);
      PlayerRoot.UpdateLayout();
      await bitmap.RenderAsync(PlayerRoot);
      await CheckVolumeAsync(bitmap);
   }



   /// <summary>Changing gain must move the slider thumb without moving or resizing the rest of the player.</summary>
   private async Task CheckVolumeAsync(RenderTargetBitmap bitmap)
   {
      TextBlock valueLabel = Readout.Children.OfType<TextBlock>().Last();
      await CheckSliderAsync(bitmap, PlayerRoot, VolumeSlider, valueLabel, Heading, Deck, Transport, Readout, QuitButton);
      Rect content = NoteBounds(Surface);
      if(Math.Abs(content.Left + content.Right - PlayerRoot.ActualWidth) > 2)
      {
         throw new InvalidOperationException($"Uncentered player {content} in {PlayerRoot.ActualWidth}.");
      }
      if(Artwork.Visibility != Visibility.Visible && PlayerRoot.ActualWidth >= 1200 && (content.Width < 840 || NoteBounds(Heading).Right > NoteBounds(Deck).Left))
      {
         throw new InvalidOperationException("Wide windows should place the title and controls side by side.");
      }
   }



   /// <summary>Measure the actual thumb and readout at the same five stops in both player windows.</summary>
   internal static async Task CheckSliderAsync(RenderTargetBitmap bitmap, FrameworkElement root, Slider volume, TextBlock valueLabel,
      params FrameworkElement[] controls)
   {
      FrameworkElement[] anchors = [volume, .. controls];
      Rect[] positions = [.. anchors.Select(Bounds)];
      double previous = double.NegativeInfinity;
      foreach(int value in new[] { 0, 9, 25, 74, 100 })
      {
         volume.Value = value;
         root.UpdateLayout();
         await bitmap.RenderAsync(root);
         Rect thumb = Bounds(Descendants(volume).OfType<Microsoft.UI.Xaml.Controls.Primitives.Thumb>().Single(item => item.ActualWidth > 0));
         if(thumb.Left <= previous || valueLabel.IsTextTrimmed || !string.Equals(valueLabel.Text, FormattableString.Invariant($"{value}%"), StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Thumb or readout did not follow volume {value}. Left {thumb.Left}, text {valueLabel.Text}.");
         }
         previous = thumb.Left;
         for(int i = 0; i < anchors.Length; ++i)
         {
            Rect box = Bounds(anchors[i]);
            Rect start = positions[i];
            if(BoundsChanged(start, box))
            {
               throw new InvalidOperationException($"At {value}% {anchors[i].Name} moved from {start} to {box}.");
            }
         }
      }

      ///////////////////////////////////////////////////////////
      // Compare controls in the same visual coordinate space. //
      ///////////////////////////////////////////////////////////
      Rect Bounds(FrameworkElement item) => item.TransformToVisual(root).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
   }



   /// <summary>Detect reflow after changing the available space.</summary>
   private static bool BoundsChanged(Rect start, Rect box) =>
      Math.Abs(box.X - start.X) > 1 || Math.Abs(box.Y - start.Y) > 1 || Math.Abs(box.Width - start.Width) > 1 || Math.Abs(box.Height - start.Height) > 1;



   /// <summary>Keep a snapshot of the measured layout.</summary>
   private async Task CaptureAsync(RenderTargetBitmap bitmap, string position)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 } folder)
      {
         string name = $"layout-{_args[1]}-{_args[2]}-{position}.png";
         using FileStream file = File.Create(Path.Combine(folder, name));
         using Windows.Storage.Streams.IRandomAccessStream stream = file.AsRandomAccessStream();
         BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
         Windows.Storage.Streams.IBuffer pixels = await bitmap.GetPixelsAsync();
         encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight,
            96, 96, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
         await encoder.FlushAsync();
      }
   }



   /// <summary>Use content coordinates so vertically scrolled controls must also fit and remain separate.</summary>
   private IEnumerable<string> CheckLayout()
   {
      if(!Descendants(Surface).OfType<TextBlock>().Any(text => text.Opacity > 0 && string.Equals(text.Text, Model.MoveLabel, StringComparison.Ordinal) &&
         text.FontSize >= int.Parse(_args[2], System.Globalization.CultureInfo.InvariantCulture) * 0.13))
      {
         throw new InvalidOperationException("Expected a scaled action label.");
      }
      var controls = new Dictionary<string, Rect>(StringComparer.Ordinal);
      foreach(FrameworkElement item in Descendants(Surface))
      {
         string id = AutomationProperties.GetAutomationId(item);
         Rect box = item.TransformToVisual(Surface).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
         if(item is TextBlock text && (text.IsTextTrimmed || box.Left < -1 || box.Right > Surface.ActualWidth + 1))
         {
            throw new InvalidOperationException($"Text outside content: {text.Text}, {box}, width {Surface.ActualWidth}.");
         }
         if(item == OutputAdvice || item == QualityLabel)
         {
            if((item == OutputAdvice) != Model.NeedsOutputCheck)
            {
               if(item.Visibility != Visibility.Collapsed)
               {
                  throw new InvalidOperationException($"Unexpected output label {id}.");
               }
               continue;
            }
            id = "Quality";
         }
         if(id is "Elapsed" && !Model.HasEngine)
         {
            if(Clock.Visibility != Visibility.Collapsed || box.Width > 0 || box.Height > 0)
            {
               throw new InvalidOperationException("An unavailable player must not show a listening clock.");
            }
            continue;
         }
         if(id is not ("Elapsed" or "Mode" or "Performance" or "Settings" or "Status" or "Stay" or "Move" or "Visuals"
            or "Transport" or "Mute" or "Volume" or "VolumeReadout" or "Quality" or "Quit"))
         {
            continue;
         }
         if(box.Width <= 0 || box.Height <= 0 || box.Left < -1 || box.Right > Surface.ActualWidth + 1 || (id is "Volume" && box.Width < 72))
         {
            throw new InvalidOperationException($"Invalid {id} bounds {box}, content width {Surface.ActualWidth}.");
         }
         foreach((string name, Rect other) in controls)
         {
            Rect overlap = box;
            overlap.Intersect(other);
            if(overlap.Width > 1 && overlap.Height > 1)
            {
               throw new InvalidOperationException($"{id} {box} overlaps {name} {other}.");
            }
         }
         controls.Add(id, box);
      }
      if(controls.Count != (Model.HasEngine ? 14 : 13))
      {
         throw new InvalidOperationException("Incomplete player controls.");
      }
      return controls.Keys.Order(StringComparer.Ordinal);
   }



   /// <summary>Traverse the realized visual tree to include template children.</summary>
   internal static IEnumerable<FrameworkElement> Descendants(DependencyObject parent)
   {
      for(int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); ++index)
      {
         DependencyObject child = VisualTreeHelper.GetChild(parent, index);
         if(child is FrameworkElement element)
         {
            yield return element;
         }
         foreach(FrameworkElement nested in Descendants(child))
         {
            yield return nested;
         }
      }
   }
}
