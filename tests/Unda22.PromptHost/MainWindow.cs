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
      ObserveLayout();
      UpdatesButton.Visibility = Visibility.Visible;
      PlayerRoot.Width = int.Parse(_args[1], System.Globalization.CultureInfo.InvariantCulture);
      PlayerRoot.Height = PlayerRoot.Width < 440 ? 340 : 460;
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
         if(id is not ("Mode" or "Performance" or "CheckUpdates" or "Status" or "Stay" or "Move" or "Visuals"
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
