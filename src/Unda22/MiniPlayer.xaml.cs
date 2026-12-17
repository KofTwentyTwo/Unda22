/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Windows.System;


namespace Unda22;

/// <summary>One light-dismiss window, sharing every control and the playback clock with the main player.</summary>
public sealed partial class MiniPlayer : Window
{
   /// <summary>Restore the full player without creating a second session.</summary>
   private readonly Action _open;



   /// <summary>Working area and icon position for the current invocation.</summary>
   private (RectInt32 Work, PointInt32 Anchor) _placement;



   /// <summary>Create the tray controls once and keep this tool window out of the task switcher.</summary>
   internal MiniPlayer(PlayerViewModel model, Action open)
   {
      Model = model;
      _open = open;
      InitializeComponent();
      Bindings.Update();
      Title = "Unda22 · Mini player";
      AppWindow.IsShownInSwitchers = false;
      var presenter = OverlappedPresenter.CreateForToolWindow();
      presenter.SetBorderAndTitleBar(false, false);
      presenter.IsResizable = false;
      presenter.IsAlwaysOnTop = true;
      AppWindow.SetPresenter(presenter);
      Deck.SizeChanged += OnDeckChanged;
      Activated += OnActivation;
      AppWindow.Closing += OnClosing;
   }



   /// <summary>Bind directly to the original transport and settings.</summary>
   private PlayerViewModel Model { get; }



   /// <summary>Move onto the icon's display before measuring at its DPI. Keep the deck inside the work area.</summary>
   internal void ShowAt(Guid icon, ElementTheme theme)
   {
      Root.RequestedTheme = theme;
      var item = new IconIdentifier { Size = (uint)Marshal.SizeOf<IconIdentifier>(), Id = icon };
      RectInt32 area = DisplayArea.Primary.WorkArea;
      PointInt32 anchor = Shell_NotifyIconGetRect(in item, out IconBounds rect) >= 0
         ? new PointInt32(rect.Left + ((rect.Right - rect.Left) / 2), rect.Top)
         : new PointInt32(area.X + area.Width - 1, area.Y + area.Height - 1);
      Place(DisplayArea.GetFromPoint(anchor, DisplayAreaFallback.Nearest).WorkArea, anchor);
      PlayerActivation.Raise(this);
      Transport.Focus(FocusState.Programmatic);
   }



   /// <summary>Measure on the target monitor and clamp to its usable area.</summary>
   private void Place(RectInt32 work, PointInt32 anchor)
   {
      _placement = (work, anchor);
      uint initial = Dpi;
      Fit(initial);
      uint destination = Dpi;
      if(destination != initial)
      {
         Fit(destination);
      }
   }



   /// <summary>Keep a wrapped output warning or longer action label inside the visible flyout.</summary>
   private void OnDeckChanged(object sender, SizeChangedEventArgs args)
   {
      if(AppWindow.IsVisible && args.NewSize.Height != args.PreviousSize.Height)
      {
         DispatcherQueue.TryEnqueue(FitIfVisible);
      }
   }



   /// <summary>Leave the XAML layout pass before resizing its top-level window.</summary>
   private void FitIfVisible()
   {
      if(_placement.Work.Width > 0 && AppWindow.IsVisible)
      {
         Fit(Dpi);
      }
   }



   /// <summary>Current monitor scale before or after the window moves.</summary>
   private uint Dpi => PlayerActivation.GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));



   /// <summary>Reserve space for the nonclient edges retained by the tool window.</summary>
   private void Fit(uint dpi)
   {
      (RectInt32 work, PointInt32 anchor) = _placement;
      double scale = dpi / 96.0;
      int frame = AppWindow.Size.Height - AppWindow.ClientSize.Height;
      double height = (Deck.ActualHeight > 0 ? Deck.ActualHeight : 232) + (frame / scale);
      var bounds = WindowBounds.AtTray(new WindowBounds(work.X, work.Y, work.Width, work.Height), anchor.X, anchor.Y, scale, height);
      AppWindow.MoveAndResize(new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
   }



   /// <summary>Only application shutdown destroys this window and its bindings.</summary>
   internal void Retire()
   {
      _placement = default;
      Deck.SizeChanged -= OnDeckChanged;
      Activated -= OnActivation;
      AppWindow.Closing -= OnClosing;
      Close();
   }



   /// <summary>Dismiss when another window receives focus.</summary>
   private void OnActivation(object sender, WindowActivatedEventArgs args)
   {
      if(args.WindowActivationState == WindowActivationState.Deactivated)
      {
         AppWindow.Hide();
      }
   }



   /// <summary>Treat Alt+F4 as dismissal while the session is alive.</summary>
   private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
   {
      args.Cancel = true;
      sender.Hide();
   }



   /// <summary>Return to the desktop on Escape.</summary>
   private void OnKeyDown(object _, KeyRoutedEventArgs args)
   {
      if(args.Key == VirtualKey.Escape)
      {
         args.Handled = true;
         AppWindow.Hide();
      }
   }



   /// <summary>Hide only this panel.</summary>
   private void OnDismiss(object _, RoutedEventArgs __) => AppWindow.Hide();



   /// <summary>Return to the same full player.</summary>
   private void OnOpen(object _, RoutedEventArgs __) => _open();



   /// <summary>Identify the registered Explorer icon by GUID.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct IconIdentifier
   {
      /// <summary>Native structure size.</summary>
      internal uint Size;



      /// <summary>Unused window identifier for GUID lookup.</summary>
      internal nint Window;



      /// <summary>Unused numeric identifier for GUID lookup.</summary>
      internal uint Index;



      /// <summary>GUID registered by the tray provider.</summary>
      internal Guid Id;
   }



   /// <summary>Physical pixel edges of the notification icon.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct IconBounds
   {
      /// <summary>Left edge.</summary>
      internal int Left;



      /// <summary>Top edge.</summary>
      internal int Top;



      /// <summary>Right edge.</summary>
      internal int Right;



      /// <summary>Bottom edge.</summary>
      internal int Bottom;
   }



   /// <summary>Locate this icon across monitors and the overflow panel.</summary>
   [LibraryImport("shell32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int Shell_NotifyIconGetRect(in IconIdentifier identifier, out IconBounds rect);
}
