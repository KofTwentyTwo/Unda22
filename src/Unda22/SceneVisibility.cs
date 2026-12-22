/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Windows.Graphics;


namespace Unda22;

/// <summary>Use only window geometry. Never capture pixels, text or other applications' identities.</summary>
internal static partial class SceneVisibility
{
   /// <summary>Walk toward the window immediately above this one.</summary>
   private const uint Previous = 3;



   /// <summary>Ask the compositor for the outer frame.</summary>
   private const uint FrameBounds = 9;



   /// <summary>Query whether the compositor has hidden a window.</summary>
   private const uint Cloaked = 14;



   /// <summary>Read the extended window flags.</summary>
   private const int ExtendedStyle = -20;



   /// <summary>Treat potentially transparent windows as uncertain coverage.</summary>
   private const long LayeredOrTransparent = 0x80020;



   /// <summary>Win32 callers can hide the HWND before XAML reports a visibility event.</summary>
   internal static bool Hidden(nint scene) => IsIconic(scene) != 0 || IsWindowVisible(scene) == 0;



   /// <summary>Subtract visible opaque windows above this surface. Uncertain coverage keeps drawing.</summary>
   internal static bool Covered(nint scene, RectInt32 screen)
   {
      if(Hidden(scene))
      {
         return true;
      }
      nint window = GetWindow(scene, Previous);
      if(window == 0)
      {
         return false;
      }
      var bounds = new Rectangle(screen.X, screen.Y, screen.Width, screen.Height);
      using var visible = new Region(bounds);
      using var identity = new Matrix();
      for(int remaining = 128; window != 0 && remaining > 0; --remaining, window = GetWindow(window, Previous))
      {
         if(IsWindowVisible(window) == 0 || IsIconic(window) != 0
            || (GetWindowLongPtrW(window, ExtendedStyle).ToInt64() & LayeredOrTransparent) != 0
            || ReadFlag(window, Cloaked, out int cloaked, 4) != 0 || cloaked != 0
            || ReadBounds(window, FrameBounds, out NativeBounds rect, 16) != 0)
         {
            continue;
         }
         var cover = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
         if(cover.IntersectsWith(bounds))
         {
            visible.Exclude(cover);
            if(visible.GetRegionScans(identity).Length == 0)
            {
               return true;
            }
         }
      }
      return false;
   }



   /// <summary>Native RECT uses edges in physical pixels.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct NativeBounds
   {
      /// <summary>Left edge in screen coordinates.</summary>
      public int Left;



      /// <summary>Top edge in screen coordinates.</summary>
      public int Top;



      /// <summary>Exclusive horizontal boundary.</summary>
      public int Right;



      /// <summary>Exclusive vertical boundary.</summary>
      public int Bottom;
   }



   /// <summary>Inspect one preceding window in Z order.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint GetWindow(nint window, uint command);



   /// <summary>Skip hidden windows.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int IsWindowVisible(nint window);



   /// <summary>Minimized windows cannot cover the scene.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int IsIconic(nint window);



   /// <summary>Exclude layered and transparent windows from occlusion estimates.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint GetWindowLongPtrW(nint window, int index);



   /// <summary>Ignore windows on inactive virtual desktops.</summary>
   [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int ReadFlag(nint window, uint attribute, out int value, uint size);



   /// <summary>Retrieve physical bounds without invisible resize margins.</summary>
   [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int ReadBounds(nint window, uint attribute, out NativeBounds value, uint size);
}
