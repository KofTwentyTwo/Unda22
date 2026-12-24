/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Graphics;


namespace Unda22;

/// <summary>Exercise WinUI hit testing and popup placement on a dedicated input desktop.</summary>
public sealed partial class MainWindow
{
   /// <summary>Leave the normal, offscreen checks independent of the system pointer.</summary>
   private async Task CheckPointerAsync(string report, bool drag)
   {
      string optIn = drag ? "UNDA22_VOLUME_DRAG_TEST" : "UNDA22_HOVER_TEST";
      if(Environment.GetEnvironmentVariable(optIn) is not "1" || GetCursorPos(out PointerPoint start) == 0)
      {
         throw new InvalidOperationException("Pointer checks require an explicit opt-in and an unlocked test desktop.");
      }
      ExplainPlayer();
      RectInt32 work = DisplayArea.GetFromPoint(new PointInt32(start.X, start.Y), DisplayAreaFallback.None)?.WorkArea
         ?? throw new InvalidOperationException("Place the pointer on the test display.");
      var presenter = (OverlappedPresenter)AppWindow.Presenter;
      presenter.SetBorderAndTitleBar(false, false);
      AppWindow.Move(new PointInt32(work.X, work.Y));
      await Task.Delay(100);
      var results = new List<string>();
      double scale = PlayerRoot.XamlRoot.RasterizationScale;
      int wide = Math.Min(1440, (int)(work.Width / scale));
      if(wide < (drag ? 1200 : 560) || work.Height < 470 * scale)
      {
         throw new InvalidOperationException("The test display cannot fit the required player layouts.");
      }
      int[] widths = drag ? [560, 340, wide] : [560, 340];
      foreach(int width in widths)
      {
         PlaceForPointer(work, start, width);
         if(results.Count == 0)
         {
            presenter.IsAlwaysOnTop = true;
            _ = PlayerActivation.Raise(this);
         }
         await Task.Delay(200);
         if(drag)
         {
            results.Add(await CheckVolumeDragAsync(start));
         }
         else
         {
            await CheckHoverSizeAsync(work, start, results);
         }
      }
      File.WriteAllLines(report, results);
   }



   /// <summary>Check each trigger and restore the cursor before the next size.</summary>
   private async Task CheckHoverSizeAsync(RectInt32 work, PointerPoint start, List<string> results)
   {
      PointerPoint last = start;
      try
      {
         foreach(FrameworkElement label in new FrameworkElement[] { Heading, ModeButton, Tempo, KeyLabel, ElapsedTime, QualityLabel })
         {
            Rect bounds = ScreenBounds(label);
            var target = new PointerPoint((int)(bounds.Left + Math.Min(20, bounds.Width / 2)), (int)(bounds.Top + (bounds.Height / 2)));
            var tip = (ToolTip)ToolTipService.GetToolTip(label);
            bool entered = false;
            bool exited = false;
            label.PointerEntered += (_, _) => entered = true;
            label.PointerExited += (_, _) => exited = true;
            await WaitForHitAreaAsync(last, target);
            if(tip.IsOpen || !CanMove(last, target) || !MovePointer(target))
            {
               throw new InvalidOperationException($"Cannot hover {label.Name} inside the foreground test window. Open {tip.IsOpen}, target {bounds}, {PointerState(last, target)}.");
            }
            last = target;
            Rect popup = await MeasureHoverAsync(label, tip, last, work, () => entered);
            var margin = new PointerPoint(AppWindow.Position.X + AppWindow.Size.Width - 30, AppWindow.Position.Y + 24);
            if(!entered || !CanMove(last, margin) || !MovePointer(margin))
            {
               throw new InvalidOperationException($"Cannot leave {label.Name} after hover.");
            }
            last = margin;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            while(!exited || tip.IsOpen || tip.IsLoaded)
            {
               if(timeout.IsCancellationRequested)
               {
                  throw new InvalidOperationException($"The {label.Name} explanation stayed open at {PlayerRoot.ActualWidth}. Exited {exited}. Open {tip.IsOpen}, loaded {tip.IsLoaded}. {PointerState(last, last)}.");
               }
               await Task.Delay(25);
            }
            // Avoid entering an adjacent label during the previous native popup's fade-out.
            await Task.Delay(350);
            results.Add($"{PlayerRoot.ActualWidth:F0} {label.Name} · {PlayerRoot.XamlRoot.RasterizationScale:P0} · {popup.Width:F0} × {popup.Height:F0}");
         }
      }
      finally
      {
         await RestorePointerAsync(last, start);
      }
      if(GetCursorPos(out PointerPoint end) == 0 || !end.Equals(start))
      {
         throw new InvalidOperationException("The desktop pointer did not return to its starting location.");
      }
   }



   /// <summary>Leave the pointer alone if the user took over or the host lost focus.</summary>
   private async Task RestorePointerAsync(PointerPoint last, PointerPoint start)
   {
      if(last.Equals(start))
      {
         return;
      }
      await WaitForHitAreaAsync(last, start);
      if(CanMove(last, start))
      {
         _ = SetCursorPos(start.X, start.Y);
      }
   }



   /// <summary>A closing native tooltip can still cover the next label for part of the fade-out.</summary>
   private async Task WaitForHitAreaAsync(PointerPoint current, PointerPoint next)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
      while(CanMove(current, current) && !CanMove(current, next) && !timeout.IsCancellationRequested)
      {
         await Task.Delay(25);
      }
   }



   /// <summary>Keep the player inside the work area. Let the test surface also cover the initial pointer position at the edge.</summary>
   private void PlaceForPointer(RectInt32 work, PointerPoint start, int width)
   {
      PlayerRoot.Margin = default;
      ResizeOverlay(width, width == 340 ? 360 : 470);
      int x = Math.Clamp(start.X - 12, work.X, work.X + work.Width - AppWindow.Size.Width);
      int y = Math.Clamp(start.Y - 12, work.Y, work.Y + work.Height - AppWindow.Size.Height);
      int left = Math.Min(x, start.X);
      int top = Math.Min(y, start.Y);
      double scale = PlayerRoot.XamlRoot.RasterizationScale;
      PlayerRoot.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
      PlayerRoot.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Top;
      PlayerRoot.Margin = new Microsoft.UI.Xaml.Thickness((x - left) / scale, (y - top) / scale, 0, 0);
      AppWindow.MoveAndResize(new RectInt32(left, top, Math.Max(x + AppWindow.Size.Width, start.X + 1) - left,
         Math.Max(y + AppWindow.Size.Height, start.Y + 1) - top));
   }



   /// <summary>Let WinUI open the tooltip and finish placement before measuring its physical screen bounds.</summary>
   private async Task<Rect> MeasureHoverAsync(FrameworkElement label, ToolTip tip, PointerPoint target, RectInt32 work, Func<bool> entered)
   {
      var text = (TextBlock)tip.Content;
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
      while(!tip.IsOpen || !text.IsLoaded || text.ActualHeight <= 0)
      {
         if(timeout.IsCancellationRequested)
         {
            throw new InvalidOperationException($"WinUI did not open {label.Name} at {PlayerRoot.ActualWidth}. Entered {entered()}, open {tip.IsOpen}, loaded {text.IsLoaded}.");
         }
         await Task.Delay(25);
         RequireHoverInput(label, target);
      }
      await Task.Delay(300);
      RequireHoverInput(label, target);
      if(!tip.IsOpen || !text.IsLoaded)
      {
         throw new InvalidOperationException($"The {label.Name} tooltip closed before measurement.");
      }
      if(string.IsNullOrWhiteSpace(text.Text) || !string.Equals(AutomationProperties.GetHelpText(label), text.Text, StringComparison.Ordinal))
      {
         throw new InvalidOperationException($"The {label.Name} explanation does not match the accessible help.");
      }
      if(text.IsTextTrimmed || text.ActualWidth <= 0 || text.ActualHeight <= 0 ||
         text.ActualWidth > tip.ActualWidth + 1 || text.ActualHeight > tip.ActualHeight + 1)
      {
         throw new InvalidOperationException($"{label.Name} text measures {text.ActualWidth} × {text.ActualHeight} in a {tip.ActualWidth} × {tip.ActualHeight} tooltip. Trimmed {text.IsTextTrimmed}.");
      }
      Rect popup = ScreenBounds(tip);
      if(popup.Contains(new Point(target.X, target.Y)))
      {
         throw new InvalidOperationException($"The {label.Name} popup covers the pointer at offset {target.X - popup.Left}, {target.Y - popup.Top} in {popup.Width} × {popup.Height}.");
      }
      if(popup.Width <= 0 || popup.Height <= 0 || popup.Left < work.X || popup.Top < work.Y ||
         popup.Right > work.X + work.Width || popup.Bottom > work.Y + work.Height)
      {
         throw new InvalidOperationException($"The {label.Name} popup at {popup}, text at {ScreenBounds(text)}, does not fit the {work.Width} × {work.Height} work area.");
      }
      return popup;
   }



   /// <summary>Distinguish desktop interruption from a failure of the tooltip under test.</summary>
   private void RequireHoverInput(FrameworkElement label, PointerPoint target)
   {
      if(PointerState(target, target) is string reason)
      {
         throw new InvalidOperationException($"Input interrupted while hovering {label.Name} ({reason}).");
      }
   }



   /// <summary>The WinUI peer reports physical pixels relative to the borderless client.</summary>
   private Rect ScreenBounds(Microsoft.UI.Xaml.FrameworkElement element)
   {
      Rect bounds = FrameworkElementAutomationPeer.CreatePeerForElement(element).GetBoundingRectangle();
      PointInt32 origin = AppWindow.Position;
      return new Rect(origin.X + bounds.X, origin.Y + bounds.Y, bounds.Width, bounds.Height);
   }



   /// <summary>Never cross windows, interrupt an existing drag or undo someone else's pointer movement.</summary>
   private bool CanMove(PointerPoint expected, PointerPoint next) => PointerState(expected, next) is null;



   /// <summary>Save pointer state before a controlled hover test.</summary>
   private string? PointerState(PointerPoint expected, PointerPoint next) =>
      PointerState(WinRT.Interop.WindowNative.GetWindowHandle(this), expected, next, dragging: false);



   /// <summary>Check ownership and input state from either the UI thread or the bounded drag worker.</summary>
   private static string? PointerState(nint window, PointerPoint expected, PointerPoint next, bool dragging)
   {
      const uint Root = 2;
      if(GetCursorPos(out PointerPoint current) == 0 || !current.Equals(expected))
      {
         return "pointer moved";
      }
      if(GetForegroundWindow() != window)
      {
         return "test window lost focus";
      }
      if(GetAncestor(WindowFromPoint(current), Root) != window)
      {
         return "start outside test window";
      }
      if(GetAncestor(WindowFromPoint(next), Root) != window)
      {
         return "target outside test window";
      }
      return (GetAsyncKeyState(1) < 0) != dragging || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 ? "unexpected button state" : null;
   }



   /// <summary>Match the screen coordinates expected by the Windows input APIs.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private readonly record struct PointerPoint(int X, int Y);



   /// <summary>Send a mouse move without clicks. Use the centre of a physical pixel across the virtual desktop.</summary>
   private static bool MovePointer(PointerPoint target)
   {
      const uint Move = 0x0001;
      const uint VirtualDesktop = 0x4000;
      const uint Absolute = 0x8000;
      var input = new MouseInput
      {
         X = Normalize(target.X, GetSystemMetrics(76), GetSystemMetrics(78)),
         Y = Normalize(target.Y, GetSystemMetrics(77), GetSystemMetrics(79)),
         Flags = Move | VirtualDesktop | Absolute,
      };
      return SendInput(1, in input, Marshal.SizeOf<MouseInput>()) == 1;

      ////////////////////////////////////////////////////////////////
      // Convert display coordinates into the absolute input range. //
      ////////////////////////////////////////////////////////////////
      static int Normalize(int position, int origin, int length) => (int)((position - origin + 0.5) * 65536 / length);
   }



   /// <summary>Match Windows x64 INPUT_MOUSE and leave wheel and time fields zero.</summary>
   [StructLayout(LayoutKind.Explicit, Size = 40)]
   private struct MouseInput
   {
      /// <summary>Horizontal pointer position in screen coordinates.</summary>
      [FieldOffset(8)] public int X;



      /// <summary>Vertical pointer position in screen coordinates.</summary>
      [FieldOffset(12)] public int Y;



      /// <summary>Native flags describing the simulated pointer motion.</summary>
      [FieldOffset(20)] public uint Flags;
   }



   /// <summary>Submit the bounded motion to Windows.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial uint SendInput(uint count, in MouseInput input, int size);



   /// <summary>Read display bounds for coordinate normalization.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int GetSystemMetrics(int index);



   /// <summary>Remember the pointer position before the test moves it.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int GetCursorPos(out PointerPoint point);



   /// <summary>Return the pointer to its original position.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetCursorPos(int x, int y);



   /// <summary>Check the foreground owner before injecting motion.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint GetForegroundWindow();



   /// <summary>Resolve the top-level owner of the hit window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint GetAncestor(nint window, uint flags);



   /// <summary>Confirm the pointer target belongs to the fixture.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WindowFromPoint(PointerPoint point);



   /// <summary>Detect user input that should interrupt the test.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial short GetAsyncKeyState(int key);
}
