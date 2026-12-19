/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;


namespace Unda22;

/// <summary>Verify gain changes across the actual slider travel.</summary>
public sealed partial class MainWindow
{
   /// <summary>Calibrate the stops with the actual slider template, then require Windows input to replay each change.</summary>
   private async Task<string> CheckVolumeDragAsync(PointerPoint start)
   {
      Thumb thumb = Descendants(VolumeSlider).OfType<Thumb>().Single(item => item.ActualWidth > 0);
      FrameworkElement track = Descendants(VolumeSlider).Single(item => item.Name is "HorizontalTrackRect");
      FrameworkElement[] anchors = [Heading, Transport, VolumeSlider, track, Readout, SettingsButton, VisualsButton, QuitButton];
      int[] stops = [0, 25, 74, 100, 0];
      var centres = new PointerPoint[stops.Length];
      for(int i = stops.Length - 1; i >= 0; --i)
      {
         VolumeSlider.Value = stops[i];
         PlayerRoot.UpdateLayout();
         await Task.Delay(100);
         centres[i] = ThumbCentre(thumb);
      }
      Rect[] original = [.. anchors.Select(VisibleBounds)];
      RequireGain(stops[0]);
      if(!CanMove(start, centres[0]) || !MovePointer(centres[0]))
      {
         throw new InvalidOperationException("The test slider must be in the foreground on an idle desktop.");
      }
      PointerPoint last = centres[0];
      var results = new List<string>();
      try
      {
         await Task.Delay(100);
         for(int i = 1; i < stops.Length; ++i)
         {
            PointerPoint from = centres[i - 1];
            PointerPoint to = centres[i];
            double scale = PlayerRoot.XamlRoot.RasterizationScale;
            var point = new Point((from.X - AppWindow.Position.X) / scale, (from.Y - AppWindow.Position.Y) / scale);
            if(Math.Sign(to.X - from.X) != Math.Sign(stops[i] - stops[i - 1]) || from.Y != to.Y ||
               !VisualTreeHelper.FindElementsInHostCoordinates(point, PlayerRoot).Contains(thumb))
            {
               throw new InvalidOperationException($"Invalid thumb position at {stops[i - 1]}%.");
            }
            int changes = await TrackDragAsync(from, to, anchors, original, target => last = target);
            RequireGain(stops[i]);
            if(ThumbCentre(thumb) != to || !CanMove(to, to))
            {
               throw new InvalidOperationException($"The thumb and pointer did not finish together at {stops[i]}%.");
            }
            results.Add($"{stops[i - 1]}% to {stops[i]}% · {changes} changes · {to.X - from.X} px");
         }
      }
      finally
      {
         await RestorePointerAsync(last, start);
      }
      if(GetCursorPos(out PointerPoint end) == 0 || end != start)
      {
         throw new InvalidOperationException("The desktop pointer did not return to its starting location.");
      }
      return $"{PlayerRoot.ActualWidth:F0} · {string.Join(" / ", results)} · {PlayerRoot.XamlRoot.RasterizationScale:P0}";
   }



   /// <summary>Restrict input to the visible portion of the control.</summary>
   private Rect VisibleBounds(FrameworkElement control)
   {
      Rect bounds = NoteBounds(control);
      if(bounds.Width <= 0 || bounds.Height <= 0 || bounds.Left < 0 || bounds.Top < 0 ||
         bounds.Right > PlayerRoot.ActualWidth + 1 || bounds.Bottom > PlayerRoot.ActualHeight + 1)
      {
         throw new InvalidOperationException($"{control.Name} is outside the player at {PlayerRoot.ActualWidth}.");
      }
      return bounds;
   }



   /// <summary>The slider automation rectangle includes thumb overhang at the ends. Use the rendered centre directly.</summary>
   private PointerPoint ThumbCentre(Thumb thumb)
   {
      Point centre = thumb.TransformToVisual(null).TransformPoint(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
      double scale = PlayerRoot.XamlRoot.RasterizationScale;
      return new PointerPoint(AppWindow.Position.X + (int)(centre.X * scale), AppWindow.Position.Y + (int)(centre.Y * scale));
   }



   /// <summary>Compare the requested gain with the model after dispatch.</summary>
   private void RequireGain(int expected)
   {
      TextBlock label = Readout.Children.OfType<TextBlock>().Last();
      if(VolumeSlider.Value != expected || Model.Volume != expected || label.IsTextTrimmed ||
         !string.Equals(label.Text, FormattableString.Invariant($"{expected}%"), StringComparison.Ordinal))
      {
         throw new InvalidOperationException($"Expected {expected}% at {PlayerRoot.ActualWidth}. Slider {VolumeSlider.Value}, model {Model.Volume}, readout {label.Text}.");
      }
   }



   /// <summary>Record input and geometry during the drag, including changes between the two endpoints.</summary>
   private async Task<int> TrackDragAsync(PointerPoint from, PointerPoint to, FrameworkElement[] anchors, Rect[] original, Action<PointerPoint> sent)
   {
      bool pressed = false;
      bool released = false;
      var values = new List<double>();
      string? movement = null;
      PointerEventHandler press = (_, args) => pressed = args.GetCurrentPoint(VolumeSlider).Properties.IsLeftButtonPressed;
      PointerEventHandler release = (_, _) => released = true;
      VolumeSlider.AddHandler(UIElement.PointerPressedEvent, press, handledEventsToo: true);
      VolumeSlider.AddHandler(UIElement.PointerReleasedEvent, release, handledEventsToo: true);
      VolumeSlider.ValueChanged += Changed;
      try
      {
         nint window = WinRT.Interop.WindowNative.GetWindowHandle(this);
         Rect slider = ScreenBounds(VolumeSlider);
         await Task.Run(() => SendSliderDrag(window, slider, from, to, sent));
         using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
         while(!released && !timeout.IsCancellationRequested)
         {
            await Task.Delay(20);
         }
         await Task.Delay(100);
         if(!pressed || !released || values.Count < 2 || !values.SequenceEqual(to.X > from.X ? values.Order() : values.OrderDescending()))
         {
            throw new InvalidOperationException($"Incomplete drag over {to.X - from.X} px. Pressed {pressed}, released {released}, values {string.Join(", ", values)}.");
         }
         movement ??= FindMovement(anchors, original);
         if(movement is not null)
         {
            throw new InvalidOperationException(movement);
         }
         return values.Count;
      }
      finally
      {
         VolumeSlider.ValueChanged -= Changed;
         VolumeSlider.RemoveHandler(UIElement.PointerPressedEvent, press);
         VolumeSlider.RemoveHandler(UIElement.PointerReleasedEvent, release);
      }

      //////////////////////////////////////////////////////////////////
      // Observe changes during the drag rather than only at release. //
      //////////////////////////////////////////////////////////////////
      void Changed(object sender, RangeBaseValueChangedEventArgs args)
      {
         values.Add(args.NewValue);
         movement ??= FindMovement(anchors, original);
      }
   }



   /// <summary>Find movement within the usable slider track.</summary>
   private string? FindMovement(FrameworkElement[] anchors, Rect[] original)
   {
      for(int i = 0; i < anchors.Length; ++i)
      {
         Rect current = NoteBounds(anchors[i]);
         Rect first = original[i];
         if(BoundsChanged(first, current))
         {
            return $"{anchors[i].Name} moved from {first} to {current} during the volume drag.";
         }
      }
      return null;
   }



   /// <summary>Give WinUI a frame between events. Release on the worker even if the UI stops responding.</summary>
   private static void SendSliderDrag(nint window, Rect slider, PointerPoint from, PointerPoint to, Action<PointerPoint> sent)
   {
      const uint LeftDown = 0x0002;
      const uint LeftUp = 0x0004;
      const int Steps = 12;
      const int SwapButton = 23;
      var down = new MouseInput { Flags = LeftDown };
      var up = new MouseInput { Flags = LeftUp };
      if(!slider.Contains(new Point(from.X, from.Y)) || !slider.Contains(new Point(to.X, to.Y)) ||
         GetSystemMetrics(SwapButton) != 0 || PointerState(window, from, to, dragging: false) is not null ||
         SendInput(1, in down, Marshal.SizeOf<MouseInput>()) != 1)
      {
         throw new InvalidOperationException("An idle test desktop with a left primary button is required.");
      }
      try
      {
         PointerPoint previous = from;
         for(int i = 1; i <= Steps; ++i)
         {
            Thread.Sleep(32);
            var point = new PointerPoint(from.X + ((to.X - from.X) * i / Steps), from.Y);
            if(PointerState(window, previous, point, dragging: true) is not null || !MovePointer(point))
            {
               throw new InvalidOperationException("Input left the foreground test slider during the drag.");
            }
            previous = point;
            sent(point);
         }
         Thread.Sleep(100);
      }
      finally
      {
         // TrackDragAsync requires the matching release event before another drag can begin.
         _ = SendInput(1, in up, Marshal.SizeOf<MouseInput>());
      }
   }
}
