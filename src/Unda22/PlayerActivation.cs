/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;


namespace Unda22;

/// <summary>Raise a window on explicit listener activation, including one already visible behind an editor.</summary>
internal static partial class PlayerActivation
{
   /// <summary>Restore visibility and request foreground access from Windows.</summary>
   internal static void Raise(Window window)
   {
      window.AppWindow.Show();
      window.AppWindow.MoveInZOrderAtTop();
      window.Activate();
      _ = SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
   }



   /// <summary>Read physical DPI even before the first XAML layout.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   internal static partial uint GetDpiForWindow(nint window);



   /// <summary>Windows decides whether this activation may take focus.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetForegroundWindow(nint window);
}
