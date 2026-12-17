/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Graphics;


namespace Unda22;

public sealed partial class MainWindow
{
   private PresentationSurface? _embedded;
   private SizeInt32 _pendingSize;
   private long _resizeAfter;



   /// <summary>Attach a real swap chain only after the listener chooses this surface.</summary>
   private void StartEmbedded(bool spectrum)
   {
      var panel = new SwapChainPanel { IsHitTestVisible = false };
      _embedded = new PresentationSurface(this, panel, OnEmbeddedFailure, spectrum ? Model : null);
      _presentations ??= static () => Graphics.BlueHour.Presentations;
      Artwork.Child = panel;
      Artwork.Visibility = Visibility.Visible;
      ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
      _pendingSize = default;
      Viewport.ChangeView(null, 0, null, disableAnimation: true);
      ActivateVisuals();
   }



   /// <summary>Debounce resizes and stop GPU work when the panel scrolls out of view or the player hides.</summary>
   private void PublishEmbedded(PlaybackInfo info)
   {
      if(_embedded is not { } surface || Artwork.XamlRoot is null)
      {
         return;
      }
      Point origin = Artwork.TransformToVisual(PlayerRoot).TransformPoint(default);
      Point scroll = Artwork.TransformToVisual(Viewport).TransformPoint(default);
      if(!AppWindow.IsVisible || scroll.Y + Artwork.ActualHeight <= 0 || scroll.Y >= Viewport.ActualHeight ||
         SceneVisibility.Hidden(WinRT.Interop.WindowNative.GetWindowHandle(this)))
      {
         surface.Stop();
         return;
      }
      surface.Publish(info);
      double scale = Artwork.XamlRoot.RasterizationScale;
      int width = (int)Math.Round(Artwork.ActualWidth * scale);
      int height = (int)Math.Round(Artwork.ActualHeight * scale);
      if(width < 1 || height < 1)
      {
         return;
      }
      if(_pendingSize.Width != width || _pendingSize.Height != height)
      {
         _pendingSize = new SizeInt32(width, height);
         _resizeAfter = Environment.TickCount64 + 125;
      }
      if(Environment.TickCount64 >= _resizeAfter)
      {
         PointInt32 window = AppWindow.Position;
         surface.Start(new RectInt32(window.X + (int)Math.Round(origin.X * scale), window.Y + (int)Math.Round(origin.Y * scale), width, height));
      }
   }



   private void OnEmbeddedFailure()
   {
      StopEmbedded();
      if(!_closed)
      {
         ReportSceneFailure("Visuals unavailable. Try again or reinstall Unda22.");
      }
   }



   private void StopEmbedded()
   {
      if(_embedded is null)
      {
         return;
      }
      _embedded.Dispose();
      _embedded = null;
      Artwork.Child = null;
      Artwork.Visibility = Visibility.Collapsed;
      if(!_closed)
      {
         ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
         ResetVisuals();
      }
   }



   private void ActivateVisuals()
   {
      VisualsButton.Flyout = null;
      VisualsButton.Click += OnStopVisuals;
      VisualsLabel.Text = "Hide visuals";
      AutomationProperties.SetName(VisualsButton, "Hide visuals");
      Explain(VisualsButton, "Hide the scene and keep the music playing.");
      _timer.Interval = TimeSpan.FromMilliseconds(25);
   }



   private void ResetVisuals()
   {
      _timer.Interval = TimeSpan.FromMilliseconds(200);
      VisualsButton.Click -= OnStopVisuals;
      VisualsLabel.Text = "Visuals";
      AutomationProperties.SetName(VisualsButton, "Visuals");
      Explain(VisualsButton, "Show the live scene in the player or on a display.");
      PopulateDisplays();
   }
}
