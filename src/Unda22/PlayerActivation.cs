/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.Graphics;


namespace Unda22;

/// <summary>Raise a window on explicit listener activation, including one already visible behind an editor.</summary>
internal static partial class PlayerActivation
{
   /// <summary>Restore visibility and request foreground access from Windows.</summary>
   internal static bool Raise(Window window)
   {
      window.AppWindow.Show();
      window.AppWindow.MoveInZOrderAtTop();
      window.Activate();
      return SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window)) != 0;
   }



   /// <summary>Read physical DPI even before the first XAML layout.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   internal static partial uint GetDpiForWindow(nint window);



   /// <summary>Windows decides whether this activation may take focus.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetForegroundWindow(nint window);



   /// <summary>Only hide the main window when Explorer can locate the icon that brings it back.</summary>
   internal static PointInt32? TrayPosition(Guid icon)
   {
      var item = new IconIdentifier { Size = (uint)Marshal.SizeOf<IconIdentifier>(), Id = icon };
      return Shell_NotifyIconGetRect(in item, out IconBounds rect) >= 0
         ? new PointInt32(rect.Left + ((rect.Right - rect.Left) / 2), rect.Top)
         : null;
   }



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
