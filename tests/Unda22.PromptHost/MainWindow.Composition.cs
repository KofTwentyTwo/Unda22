/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using System.Numerics;
using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Unda22.Graphics;
using Windows.Graphics;
using Windows.Graphics.Imaging;


namespace Unda22;

/// <summary>Exercise composition through the player layout.</summary>
public sealed partial class MainWindow
{
   /// <summary>Repeated paused ticks must reuse measurements until the layout changes.</summary>
   private void CheckPlacement()
   {
      Placement placement = MeasurePlacement();
      if(placement.Origin != Artwork.TransformToVisual(PlayerRoot).TransformPoint(default) ||
         placement.Scroll != Artwork.TransformToVisual(Viewport).TransformPoint(default))
      {
         throw new InvalidOperationException("Stale artwork placement after resizing or scrolling.");
      }
      for(int tick = 0; tick < 1000; ++tick)
      {
         if(!ReferenceEquals(placement, MeasurePlacement()))
         {
            throw new InvalidOperationException("Unchanged player layout rebuilt its XAML transforms.");
         }
      }
   }



   /// <summary>Verify fresh coordinates after scrolling and restoring the embedded panel.</summary>
   private async Task CheckScrollingAsync(CancellationToken token)
   {
      CheckPlacement();
      if(Viewport.ScrollableHeight > 0)
      {
         double start = Viewport.VerticalOffset;
         double target = start == 0 ? Viewport.ScrollableHeight : 0;
         foreach(double offset in new[] { target, start })
         {
            Viewport.ChangeView(null, offset, null, true);
            do
            {
               await Task.Delay(20, token);
               PlayerRoot.UpdateLayout();
            } while(Math.Abs(Viewport.VerticalOffset - offset) > 1);
            CheckPlacement();
         }
      }
   }



   /// <summary>Exercise both panel placements without activating a physical display or opening audio.</summary>
   private async Task CheckCompositionAsync(string report)
   {
      ((OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      PlayerRoot.Width = PlayerRoot.Height = double.NaN;
      PlayerRoot.RequestedTheme = ElementTheme.Light;
      var results = new List<string>();
      var embedded = new SwapChainPanel();
      Artwork.Child = embedded;
      Artwork.Visibility = Visibility.Visible;
      double scale = PlayerRoot.XamlRoot.RasterizationScale;
      await CheckPanelAsync(embedded, results,
         [("player", 1142, 1242), ("portrait", (int)Math.Ceiling(342 * scale), (int)Math.Ceiling(1320 * scale)),
          ("compact", (int)Math.Ceiling(320 * scale), (int)Math.Ceiling(340 * scale)), ("wide", 2220, 690)]);

      Artwork.Child = null;
      Artwork.Visibility = Visibility.Collapsed;
      var surface = new SwapChainPanel();
      Grid.SetRowSpan(surface, 2);
      PlayerRoot.Children.Add(surface);
      await CheckPanelAsync(surface, results,
         [("surface", 2000, 843), ("vertical", 1080, 1920), ("uhd", 3840, 2160), ("ultrawide", 5120, 2160)]);
      File.WriteAllLines(report, results);
   }



   /// <summary>Validate the presentation at each requested size.</summary>
   private async Task CheckPanelAsync(SwapChainPanel panel, List<string> results, (string Name, int Width, int Height)[] sizes)
   {
      var info = new PlaybackInfo { Position = 22, SourceRate = 96000, State = PlaybackState.Paused };
      var full = new Vector4(65535);
      var feed = new SceneFeed();
      bool failed = false;
      using var renderer = new PanelRenderer(panel, feed, true, _ => false, () => failed = true, NullActivityLog.Instance);
      foreach((string name, int width, int height) in sizes)
      {
         AppWindow.ResizeClient(new SizeInt32(width, height));
         using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
         do
         {
            await Task.Delay(20, timeout.Token);
            PlayerRoot.UpdateLayout();
         } while(!panel.IsLoaded || Math.Abs(PlayerRoot.ActualWidth * PlayerRoot.XamlRoot.RasterizationScale - width) > 1 ||
            Math.Abs(PlayerRoot.ActualHeight * PlayerRoot.XamlRoot.RasterizationScale - height) > 1);

         if(panel == Artwork.Child)
         {
            await CheckScrollingAsync(timeout.Token);
         }
         RectInt32 bounds = WindowFrame.Bounds(this, panel);
         if(AppWindow.ClientSize.Width != width || AppWindow.ClientSize.Height != height)
         {
            throw new InvalidOperationException($"Windows did not provide the requested {width}x{height} client.");
         }
         if(panel != Artwork.Child && (Math.Abs(bounds.Width - width) > 1 || Math.Abs(bounds.Height - height) > 1))
         {
            throw new InvalidOperationException("The full-window panel did not fill the client area.");
         }
         long before = feed.Draws;
         feed.Publish(info, new SpectrumLevels(full, full, full, full, full, full));
         await CheckAsync("spectrum", PlayerScene.Spectrum);
         feed.Publish(info, needles: new Vector2(0.48f, 1.11f));
         await CheckAsync("vu", PlayerScene.StereoVu);
         feed.Publish(info);
         await CheckAsync("eclipse", PlayerScene.BlueHour);

         /////////////////////////////////////////////////////
         // Compare a single panel with the expected scene. //
         /////////////////////////////////////////////////////
         async Task CheckAsync(string style, PlayerScene scene)
         {
            do
            {
               renderer.Start(AppWindow.Position);
               await Task.Delay(20, timeout.Token);
               if(failed)
               {
                  throw new InvalidOperationException($"Could not present {name} {style}.");
               }
            } while(feed.Draws <= before || renderer.Bounds.Width != bounds.Width || renderer.Bounds.Height != bounds.Height);
            before = feed.Draws;
            await CheckFrameAsync($"panel-{name}-{style}", bounds, pixels => pixels.RequireScene(scene));
            results.Add(FormattableString.Invariant($"{name}-{style} {width}x{height} {bounds.Width}x{bounds.Height} {panel.CompositionScaleX}"));
         }
      }
   }



   /// <summary>The compositor can still be showing the previous frame when Present returns.</summary>
   private async Task CheckFrameAsync(string name, RectInt32 bounds, Action<PanelPixels> check)
   {
      for(int attempt = 0; ; ++attempt)
      {
         using SoftwareBitmap image = await WindowFrame.ReadAsync(this);
         try
         {
            check(new PanelPixels(image, bounds));
         }
         catch(InvalidOperationException) when(attempt < 2)
         {
            await Task.Delay(60);
            continue;
         }
         finally
         {
            await SaveAsync(image, name);
         }
         return;
      }
   }



   /// <summary>Retain a frame for diagnosing layout failures.</summary>
   private static async Task SaveAsync(SoftwareBitmap image, string name)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 } folder)
      {
         await using FileStream file = File.Create(Path.Combine(folder, name + ".png"));
         using Windows.Storage.Streams.IRandomAccessStream stream = file.AsRandomAccessStream();
         BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
         encoder.SetSoftwareBitmap(image);
         await encoder.FlushAsync();
      }
   }
}
