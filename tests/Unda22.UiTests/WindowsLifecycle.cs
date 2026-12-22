/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using FlaUI.Core.Tools;


namespace Unda22.UiTests;

/// <summary>Target only windows and the notification icon of the process launched by this test.</summary>
internal sealed partial class WindowsLifecycle
{
   /// <summary>Restrict lifecycle actions to the test player.</summary>
   private readonly Process _player;



   /// <summary>Identify the fixture notification icon.</summary>
   private readonly Guid _icon;



   /// <summary>Exercise Windows lifecycle events only against the test application.</summary>
   internal WindowsLifecycle(Process player)
   {
      _player = player;
      Assert.True(Environment.Is64BitProcess);
      string path = player.MainModule?.FileName ?? throw new InvalidOperationException("Missing test player path.");
      Assert.Equal("Unda22.exe", Path.GetFileName(path), ignoreCase: true);
      // H.NotifyIcon 2.4.1 uses the first 16 digest bytes of the process path with an empty postfix.
      _icon = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(path + "_")).AsSpan(0, 16));
   }



   /// <summary>Post only to the focused child of the test player. Never synthesize desktop-wide input.</summary>
   internal void Press(nint player, Windows.System.VirtualKey key)
   {
      const uint KeyDown = 0x100;
      const uint KeyUp = 0x101;
      nint focus = FocusedChild(player);
      uint scan = MapVirtualKeyW((uint)key, 0);
      Assert.NotEqual(0u, scan);
      uint state = (scan << 16) | 1u;
      if(key is Windows.System.VirtualKey.Right or Windows.System.VirtualKey.Left or Windows.System.VirtualKey.PageDown)
      {
         state |= 1u << 24;
      }
      Assert.NotEqual(0, PostMessageW(focus, KeyDown, (uint)key, (nint)state));
      Assert.NotEqual(0, PostMessageW(focus, KeyUp, (uint)key, (nint)(state | 0xc0000000)));
   }



   /// <summary>Move one pixel within our own foreground scene. Never click, cross windows or reverse a user's motion.</summary>
   internal void PointerMotion(nint surface, System.Drawing.Rectangle bounds, Func<bool> revealed)
   {
      const uint Root = 2;
      Assert.NotEqual(0, FocusedChild(surface));
      Assert.True(GetCursorPos(out PointerPoint start) != 0, "Pointer test requires an unlocked interactive input desktop.");
      var next = new PointerPoint { X = start.X + (start.X < bounds.Right - 1 ? 1 : -1), Y = start.Y };
      Assert.Equal(surface, GetForegroundWindow());
      Assert.True(GetAncestor(WindowFromPoint(start), Root) == surface && GetAncestor(WindowFromPoint(next), Root) == surface,
         "The pointer must be inside the test display.");
      Assert.NotEqual(0, SetCursorPos(next.X, next.Y));
      try
      {
         Assert.True(Retry.WhileFalse(revealed, TimeSpan.FromSeconds(2)).Success, "Pointer movement did not reveal Exit.");
      }
      finally
      {
         if(GetCursorPos(out PointerPoint current) != 0 && current.X == next.X && current.Y == next.Y
            && GetForegroundWindow() == surface && GetAncestor(WindowFromPoint(start), Root) == surface)
         {
            Assert.NotEqual(0, SetCursorPos(start.X, start.Y));
         }
      }
   }



   /// <summary>Match the Windows screen coordinate layout.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct PointerPoint
   {
      /// <summary>Horizontal screen coordinate.</summary>
      internal int X;



      /// <summary>Vertical screen coordinate.</summary>
      internal int Y;
   }



   /// <summary>Measure the player's scale independently of the automation process's DPI context.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   internal static partial uint GetDpiForWindow(nint window);



   /// <summary>Use one coordinate system for UI Automation and screen pixel reads.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   internal static partial nint SetThreadDpiAwarenessContext(nint context);



   /// <summary>Check foreground ownership before interacting with a window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   internal static partial nint GetForegroundWindow();



   /// <summary>Expose only the test window for frame verification without redirecting keyboard input.</summary>
   internal static void ShowForInspection(Process player, nint handle, bool topmost = true)
   {
      const uint KeepSizePositionAndActivation = 0x0001 | 0x0002 | 0x0010;
      const uint ShowWindow = 0x0040;
      player.Refresh();
      Assert.NotEqual(0, handle);
      Assert.Equal(player.MainWindowHandle, handle);
      Assert.NotEqual(0, SetWindowPos(handle, topmost ? -1 : -2, 0, 0, 0, 0, KeepSizePositionAndActivation | ShowWindow));
   }



   /// <summary>The topmost flag belongs to the test process and ends when the test closes it.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetWindowPos(nint handle, nint after, int x, int y, int width, int height, uint flags);



   /// <summary>Resolve the target under the pointer.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WindowFromPoint(PointerPoint point);



   /// <summary>Read the original pointer location.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int GetCursorPos(out PointerPoint point);



   /// <summary>Restore the pointer after a controlled test.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetCursorPos(int x, int y);



   /// <summary>Only the input window owned by this player may receive test messages.</summary>
   private nint FocusedChild(nint player)
   {
      const uint Root = 2;
      Assert.False(_player.HasExited);
      uint thread = GetWindowThreadProcessId(player, out uint owner);
      Assert.Equal((uint)_player.Id, owner);
      Assert.NotEqual(0u, thread);
      var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
      Assert.NotEqual(0, GetGUIThreadInfo(thread, ref info));
      Assert.NotEqual(0, info.Focus);
      Assert.Equal(player, GetAncestor(info.Focus, Root));
      Assert.Equal(thread, GetWindowThreadProcessId(info.Focus, out uint focusedOwner));
      Assert.Equal(owner, focusedOwner);
      return info.Focus;
   }



   /// <summary>Focus and owner handles are sufficient. Windows fills the remaining GUITHREADINFO fields.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct GuiThreadInfo
   {
      /// <summary>Report the native GUI information structure size.</summary>
      internal uint Size;



      /// <summary>Capture thread focus and menu state.</summary>
      internal uint Flags;



      /// <summary>Identify the active window on the target thread.</summary>
      internal nint Active;



      /// <summary>Verify keyboard focus before sending input.</summary>
      internal nint Focus;



      /// <summary>Detect an existing mouse capture.</summary>
      internal nint Capture;



      /// <summary>Avoid input while a menu owns the thread.</summary>
      internal nint MenuOwner;



      /// <summary>Detect an active move or resize operation.</summary>
      internal nint MoveSize;



      /// <summary>Match the native caret owner slot.</summary>
      internal nint Caret;



      /// <summary>Preserve the native caret rectangle layout.</summary>
      internal Bounds Area;
   }



   /// <summary>Identify the active GUI thread and focus target.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);



   /// <summary>Resolve the top-level owner of a child window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint GetAncestor(nint window, uint flags);



   /// <summary>Translate a virtual key for the target message.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial uint MapVirtualKeyW(uint code, uint mapping);



   /// <summary>Post input to the test handle without blocking its UI thread.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int PostMessageW(nint window, uint message, nuint key, nint state);



   /// <summary>Test both complete gestures and an isolated double-click that cannot be masked by an earlier single click.</summary>
   internal enum TrayGesture
   {
      /// <summary>Exercise the compact tray controller.</summary>
      SingleClick,



      /// <summary>Exercise the complete double-click sequence.</summary>
      DoubleClick,



      /// <summary>Send only the double-click notification.</summary>
      DoubleClickNotification,



      /// <summary>Open the icon's context menu without moving the pointer.</summary>
      ContextMenu,
   }



   /// <summary>Send H.NotifyIcon 2.4.1 the shell callback without moving the desktop pointer.</summary>
   internal void ClickTray(TrayGesture gesture)
   {
      const uint CallbackMessage = 0x0400;
      const int LeftDown = 0x0201;
      const int LeftUp = 0x0202;
      const int LeftDoubleClick = 0x0203;
      WaitForIcon(present: true);
      nint callback = FindWindow("H.NotifyIcon_");
      if(gesture == TrayGesture.ContextMenu)
      {
         const int RightDown = 0x0204;
         const int RightUp = 0x0205;
         Send(callback, CallbackMessage, 0, RightDown);
         // The native menu runs a modal loop until the test selects an item.
         Assert.NotEqual(0, PostMessageW(callback, CallbackMessage, 0, RightUp));
         return;
      }
      if(gesture is not TrayGesture.DoubleClickNotification)
      {
         Send(callback, CallbackMessage, 0, LeftDown);
         Send(callback, CallbackMessage, 0, LeftUp);
      }
      if(gesture is not TrayGesture.SingleClick)
      {
         Send(callback, CallbackMessage, 0, LeftDoubleClick);
         Send(callback, CallbackMessage, 0, LeftUp);
      }
   }



   /// <summary>Emulate Explorer losing the single test icon. Verify recovery using the shell itself.</summary>
   internal void RecreateTaskbar(Action? whileMissing = null)
   {
      const uint DeleteIcon = 2;
      const uint UseGuid = 0x20;
      nint callback = FindWindow("H.NotifyIcon_");
      WaitForIcon(present: true);
      var data = new IconData { Size = (uint)Marshal.SizeOf<IconData>(), Flags = UseGuid, Window = callback, Id = _icon };
      uint notification = RegisterWindowMessageW("TaskbarCreated");
      Assert.NotEqual(0u, notification);
      Assert.NotEqual(0, Shell_NotifyIconW(DeleteIcon, in data));
      WaitForIcon(present: false);
      whileMissing?.Invoke();
      Send(callback, notification, 0, 0);
      WaitForIcon(present: true);
   }



   /// <summary>Use the current screen dimensions as a notification without changing any Windows setting.</summary>
   internal void DisplayChanged(int width, int height)
   {
      const uint DisplayChange = 0x007e;
      Send(FindWindow(".NET-BroadcastEventWindow."), DisplayChange, 32, (height << 16) | width);
   }



   /// <summary>Exercise managed power callbacks without putting the workstation to sleep.</summary>
   internal void PowerChanged(bool suspend)
   {
      const uint PowerBroadcast = 0x0218;
      const uint Suspend = 4;
      const uint ResumeSuspend = 7;
      Send(FindWindow(".NET-BroadcastEventWindow."), PowerBroadcast, suspend ? Suspend : ResumeSuspend, 0);
   }



   /// <summary>Wake only the test player's HWND, as if it missed the earlier suspend broadcast.</summary>
   internal void AutomaticWake(nint player)
   {
      const uint PowerBroadcast = 0x0218;
      const uint ResumeAutomatic = 0x0012;
      Send(player, PowerBroadcast, ResumeAutomatic, 0);
   }



   /// <summary>The notification area can place icons in its overflow pane.</summary>
   internal void WaitForIcon(bool present)
   {
      var item = new IconIdentifier { Size = (uint)Marshal.SizeOf<IconIdentifier>(), Id = _icon };
      int result = 0;
      bool matches = Retry.WhileFalse(() =>
      {
         result = Shell_NotifyIconGetRect(in item, out _);
         return (result >= 0) == present;
      }, TimeSpan.FromSeconds(3)).Success;
      Assert.True(matches, $"Expected tray registration {present}, Shell_NotifyIconGetRect returned 0x{result:X8}.");
   }



   /// <summary>Include hidden WinUI windows that failed before receiving a title or an automation peer.</summary>
   internal unsafe void RequireOnlyPlayerWindow(nint player)
   {
      Assert.NotEqual(0u, GetWindowThreadProcessId(player, out uint owner));
      Assert.Equal((uint)_player.Id, owner);
      char* name = stackalloc char[256];
      int length = GetClassNameW(player, name, 256);
      Assert.True(length > 0);
      Assert.Equal(player, FindWindow(new string(name, 0, length)));
   }



   /// <summary>Enumerate only top-level windows, reading class names after verifying the owner.</summary>
   private unsafe nint FindWindow(string prefix)
   {
      char* name = stackalloc char[256];
      nint found = 0;
      nint current = 0;
      var seen = new HashSet<nint>();
      while((current = FindWindowExW(0, current, 0, 0)) != 0 && seen.Add(current))
      {
         if(GetWindowThreadProcessId(current, out uint id) == 0 || id != _player.Id)
         {
            continue;
         }

         int length = GetClassNameW(current, name, 256);
         if(length > 0 && new ReadOnlySpan<char>(name, length).StartsWith(prefix, StringComparison.Ordinal))
         {
            Assert.True(found == 0, $"More than one {prefix} window belongs to the test player.");
            found = current;
         }
      }
      Assert.True(found != 0 && !_player.HasExited, $"Missing test player callback {prefix}.");
      return found;
   }



   /// <summary>Refuse stale handles, broadcasts and hung recipients.</summary>
   private void Send(nint window, uint message, nuint wParam, nint lParam)
   {
      const uint AbortIfHung = 2;
      Assert.False(_player.HasExited);
      Assert.NotEqual(0u, GetWindowThreadProcessId(window, out uint owner));
      Assert.Equal((uint)_player.Id, owner);
      Assert.NotEqual(0, SendMessageTimeoutW(window, message, wParam, lParam, AbortIfHung, 3000, out _));
   }



   /// <summary>Windows x64 NOTIFYICONDATAW. Only the identity fields are used for removal.</summary>
   [StructLayout(LayoutKind.Explicit, Size = 976)]
   private struct IconData
   {
      /// <summary>Match the native notification data size.</summary>
      [FieldOffset(0)] internal uint Size;



      /// <summary>Address the icon owner window.</summary>
      [FieldOffset(8)] internal nint Window;



      /// <summary>Select the notification fields provided.</summary>
      [FieldOffset(20)] internal uint Flags;



      /// <summary>Identify the icon independently of the handle.</summary>
      [FieldOffset(952)] internal Guid Id;
   }



   /// <summary>Match the notification icon identity used by the shell.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct IconIdentifier
   {
      /// <summary>Declare the shell icon identifier size.</summary>
      internal uint Size;



      /// <summary>Use the fixture owner for icon lookup.</summary>
      internal nint Window;



      /// <summary>Preserve the native icon index slot.</summary>
      internal uint Index;



      /// <summary>Match the registered icon GUID.</summary>
      internal Guid Id;
   }



   /// <summary>Represent the screen rectangle returned for the tray icon.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private struct Bounds
   {
      /// <summary>Left edge of the shell icon.</summary>
      internal int Left;



      /// <summary>Top edge of the shell icon.</summary>
      internal int Top;



      /// <summary>Exclusive right boundary of the shell icon.</summary>
      internal int Right;



      /// <summary>Exclusive bottom boundary of the shell icon.</summary>
      internal int Bottom;
   }



   /// <summary>Locate the player icon within the notification area.</summary>
   [LibraryImport("shell32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int Shell_NotifyIconGetRect(in IconIdentifier identifier, out Bounds rect);



   /// <summary>Exercise the shell notification API for the test icon.</summary>
   [LibraryImport("shell32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int Shell_NotifyIconW(uint command, in IconData data);



   /// <summary>Obtain the system message used when the shell restarts.</summary>
   [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial uint RegisterWindowMessageW(string name);



   /// <summary>Find the expected child or message-only window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint FindWindowExW(nint parent, nint after, nint className, nint title);



   /// <summary>Check the process identity before sending a message.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial uint GetWindowThreadProcessId(nint window, out uint process);



   /// <summary>Confirm the window class before treating a handle as the target.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static unsafe partial int GetClassNameW(nint window, char* name, int capacity);



   /// <summary>Bound the wait so a stalled UI cannot hang the suite.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint SendMessageTimeoutW(nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);
}
