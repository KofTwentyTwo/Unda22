/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Measure the linked player markup in an isolated WinUI process, without an audio session or system changes.</summary>
public sealed partial class MainWindow : Window
{
   private readonly string[] _args = Environment.GetCommandLineArgs();



   public MainWindow()
   {
      InitializeComponent();
      Bindings.Update();
      ObserveLayout();
      PlayerRoot.Width = int.Parse(_args[1], System.Globalization.CultureInfo.InvariantCulture);
      PlayerRoot.Height = PlayerRoot.Width switch { < 440 => 340, < 900 => 460, < 1800 => 720, _ => 864 };
      AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(1024, 900));
      PlayerRoot.Loaded += Measure;
   }



   public LayoutSample Model { get; } = new();



   /// <summary>Enlarge rendered text, including the button templates, after normal layout has been applied.</summary>
   private async void Measure(object sender, RoutedEventArgs args)
   {
      PlayerRoot.Loaded -= Measure;
      string report = _args[3];
      try
      {
         var bitmap = new RenderTargetBitmap();
         await bitmap.RenderAsync(PlayerRoot);
         double scale = int.Parse(_args[2], System.Globalization.CultureInfo.InvariantCulture) / 100.0;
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
         File.WriteAllLines(report, elements);
      }
      catch(Exception error)
      {
         File.WriteAllText(report, error.ToString());
         Environment.ExitCode = 1;
      }
      finally
      {
         Close();
      }
   }



   /// <summary>Exercise the actual embedded panel layout without starting a device or a second player.</summary>
   private async Task CheckArtworkAsync(RenderTargetBitmap bitmap, double scale)
   {
      Artwork.Visibility = Visibility.Visible;
      VisualsLabel.Text = "Hide visuals";
      ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
      Heading.FontSize *= scale;
      Viewport.ChangeView(null, 0, null, disableAnimation: true);
      PlayerRoot.UpdateLayout();
      await bitmap.RenderAsync(PlayerRoot);
      await CaptureAsync(bitmap, "embedded");
      CheckLayout();
      Rect panel = Artwork.TransformToVisual(Surface).TransformBounds(new Rect(0, 0, Artwork.ActualWidth, Artwork.ActualHeight));
      Rect deck = Deck.TransformToVisual(Surface).TransformBounds(new Rect(0, 0, Deck.ActualWidth, Deck.ActualHeight));
      if(panel.Width < 220 || panel.Height < 128 || (PlayerRoot.Width >= 920 ? panel.Right > deck.Left : panel.Bottom > deck.Top))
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
      Slider volume = VolumeSlider;
      TextBlock valueLabel = Readout.Children.OfType<TextBlock>().Last();
      var anchors = new FrameworkElement[] { Heading, Deck, Transport, volume, Readout, QuitButton };
      Rect[] positions = [.. anchors.Select(Bounds)];
      double previous = double.NegativeInfinity;
      foreach(int value in new[] { 0, 9, 25, 74, 100 })
      {
         volume.Value = value;
         PlayerRoot.UpdateLayout();
         await bitmap.RenderAsync(PlayerRoot);
         Rect thumb = Bounds(Descendants(volume).OfType<Microsoft.UI.Xaml.Controls.Primitives.Thumb>().Single(item => item.ActualWidth > 0));
         if(thumb.Left <= previous || !string.Equals(valueLabel.Text, FormattableString.Invariant($"{value}%"), StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Thumb or readout did not follow volume {value}. Left {thumb.Left}, text {valueLabel.Text}.");
         }
         previous = thumb.Left;
         for(int i = 0; i < anchors.Length; ++i)
         {
            Rect box = Bounds(anchors[i]);
            Rect start = positions[i];
            if(Math.Abs(box.X - start.X) > 1 || Math.Abs(box.Y - start.Y) > 1 || Math.Abs(box.Width - start.Width) > 1)
            {
               throw new InvalidOperationException($"At {value}% {anchors[i].Name} moved from {start} to {box}.");
            }
         }
      }

      Rect content = Bounds(Surface);
      if(Math.Abs(content.Left + content.Right - PlayerRoot.ActualWidth) > 2)
      {
         throw new InvalidOperationException($"Uncentered player {content} in {PlayerRoot.ActualWidth}.");
      }
      if(Artwork.Visibility != Visibility.Visible && PlayerRoot.ActualWidth >= 1200 && (content.Width < 840 || positions[0].Right > positions[1].Left))
      {
         throw new InvalidOperationException("Wide windows should place the title and controls side by side.");
      }

      Rect Bounds(FrameworkElement item) => item.TransformToVisual(PlayerRoot).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));
   }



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
      if(!Descendants(Surface).OfType<TextBlock>().Any(text => string.Equals(text.Text, Model.MoveLabel, StringComparison.Ordinal) &&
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
         if(id is not ("Mode" or "Performance" or "Settings" or "Status" or "Stay" or "Move" or "Visuals"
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
      if(controls.Count != 13)
      {
         throw new InvalidOperationException("Incomplete player controls.");
      }
      return controls.Keys.Order(StringComparer.Ordinal);
   }



   private static IEnumerable<FrameworkElement> Descendants(DependencyObject parent)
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
