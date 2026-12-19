/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Graphics;


namespace Unda22;

/// <summary>Coordinate the embedded and full-screen scene owners.</summary>
public sealed partial class MainWindow
{
   /// <summary>Keep the in-window renderer separate from full screen.</summary>
   private PresentationSurface? _embedded;



   /// <summary>Prepare the panel now. Wait for the splash to finish before starting its swap chain.</summary>
   private void StartEmbedded(PlayerScene choice)
   {
      var panel = new SwapChainPanel { IsHitTestVisible = false };
      _embedded = new PresentationSurface(this, panel, OnEmbeddedFailure, Model, choice);
      _presentations ??= static () => Graphics.BlueHour.Presentations;
      Artwork.Child = panel;
      Artwork.Visibility = Visibility.Visible;
      ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
      Viewport.ChangeView(null, 0, null, disableAnimation: true);
   }



   /// <summary>Debounce resizes and stop GPU work when the panel scrolls out of view or the player hides.</summary>
   private void PublishEmbedded(PlaybackInfo info)
   {
      if(_overlay is not null || _embedded is not { } surface || Artwork.XamlRoot is null)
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
      PointInt32 window = AppWindow.Position;
      surface.Start(new PointInt32(window.X + (int)Math.Round(origin.X * scale), window.Y + (int)Math.Round(origin.Y * scale)));
   }



   /// <summary>Handle a drawing failure without interrupting the transport.</summary>
   private void OnEmbeddedFailure()
   {
      StopEmbedded();
      if(!_sessionEnded)
      {
         ReportSceneFailure("Visuals unavailable. Try again or reinstall Unda22.");
      }
   }



   /// <summary>Release the embedded renderer before switching surfaces.</summary>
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
      if(!_sessionEnded)
      {
         ArrangePlayer(PlayerRoot.ActualWidth, PlayerRoot.ActualHeight);
         ResetVisuals();
      }
   }



   /// <summary>Track the visible choice independently of saved preferences.</summary>
   private PlayerScene? _activeVisual;



   /// <summary>Remember the destination while presentation is active.</summary>
   private DisplayArea? _display;



   /// <summary>Share scene choices between presentation and player controls.</summary>
   private Flyout CreatePicker() => VisualPicker.Create(() => (_activeVisual, _display), (style, display) =>
   {
      ChangeVisual(style, display);
      if(!_sessionEnded && _activeVisual == style && _settings.Visual != style)
      {
         _settings.Visual = style;
         SavePreferences();
      }
   });



   /// <summary>Switch style in place. Only changing destination retires the existing presentation.</summary>
   private void ChangeVisual(PlayerScene? choice, DisplayArea? area)
   {
      if(_sessionEnded)
      {
         return;
      }
      try
      {
         ClearSceneFailure();
         if(choice is not { } style)
         {
            StopVisuals();
            return;
         }
         if(area is not null)
         {
            ulong id = area.DisplayId.Value;
            area = VisualPicker.ConnectedDisplays().FirstOrDefault(display => display.DisplayId.Value == id)
               ?? throw new InvalidOperationException("Display disconnected.");
         }
         if(_activeVisual is not null && _display?.DisplayId.Value == area?.DisplayId.Value)
         {
            if(choice == _activeVisual)
            {
               return;
            }
            _embedded?.Select(style);
            _scene?.Select(style);
         }
         else
         {
            StopVisuals();
            if(area is null)
            {
               StartEmbedded(style);
            }
            else
            {
               StartScene(area, style);
            }
         }
         DescribeVisual(style, area);
      }
      catch(Exception error) when(error is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException or DllNotFoundException)
      {
         ((App)Application.Current).Activity.Error("Could not load the visual renderer.", error);
         StopVisuals();
         ReportSceneFailure("Visuals unavailable. Reinstall Unda22 to restore them.");
      }
      catch(Exception error) when(error is COMException or ArgumentException or InvalidOperationException)
      {
         ((App)Application.Current).Activity.Error("The selected screen is no longer available.", error);
         StopVisuals();
         ReportSceneFailure("Display unavailable. Select a display to retry.");
      }
   }



   /// <summary>Describe the selected scene for control feedback.</summary>
   private void DescribeVisual(PlayerScene style, DisplayArea? area)
   {
      _display = area;
      _activeVisual = style;
      _timer.Interval = TimeSpan.FromMilliseconds(25);
      string status = style.Label() + (area is null ? " · In player" : " · Full screen");
      Activity.Info($"Visuals · Selected {status}.");
      AutomationProperties.SetItemStatus(VisualsButton, status);
      Eye.Glyph = "\uE73E";
      Explain(VisualsButton, status + ". Change the visual, move it or turn it off.");
   }



   /// <summary>Stop active presentation work before shutdown.</summary>
   private void StopVisuals()
   {
      if(_scene is { } previous)
      {
         _scene = null;
         previous.Closed -= OnSceneClosed;
         previous.Close();
         ResetVisuals();
      }
      StopEmbedded();
   }



   /// <summary>Restore the player after a presentation change.</summary>
   private void ResetVisuals()
   {
      if(_activeVisual is { } previous)
      {
         Activity.Info($"Visuals · Closed {previous.Label()}.");
      }
      _activeVisual = null;
      _display = null;
      _timer.Interval = TimeSpan.FromMilliseconds(200);
      Eye.Glyph = "\uE7B3";
      AutomationProperties.SetItemStatus(VisualsButton, string.Empty);
      Explain(VisualsButton, VisualsHelp);
   }
}
