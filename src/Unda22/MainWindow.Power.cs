/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Win32;


namespace Unda22;

/// <summary>Stop the output before sleep and recheck on automatic wake even without a preceding suspend.</summary>
public sealed partial class MainWindow
{
   /// <summary>SystemEvents runs on its own thread. Stop the output there before touching the dispatcher.</summary>
   private void OnPowerChanged(object sender, PowerModeChangedEventArgs args)
   {
      if(args.Mode == PowerModes.Suspend)
      {
         InterruptOutput("Suspend");
      }
   }



   /// <summary>Preserve the performance. Repeated notifications never choose a device or press Play.</summary>
   private void InterruptOutput(string reason)
   {
      Model.SuspendOutput();
      _dispatcher.TryEnqueue(DispatcherQueuePriority.High, () =>
      {
         if(!_sessionEnded)
         {
            Activity.Info($"Power · {reason}. Output requires deliberate playback.");
            Model.Refresh();
            _scene?.Close();
         }
      });
   }



   /// <summary>SystemEvents omits PBT_APMRESUMEAUTOMATIC. Observe it on our top-level HWND, including in the tray.</summary>
   private unsafe void ObserveAutomaticWake()
   {
      nint window = WinRT.Interop.WindowNative.GetWindowHandle(this);
      var owner = GCHandle.Alloc(this);
      if(SetWindowSubclass(window, &ObservePowerMessage, 1, GCHandle.ToIntPtr(owner)) == 0)
      {
         owner.Free();
         throw new InvalidOperationException("Windows could not register the audio wake safeguard.");
      }
   }



   /// <summary>Forward every message. A later user-present notification must not cancel a new Play.</summary>
   [UnmanagedCallersOnly]
   private static unsafe nint ObservePowerMessage(nint window, uint message, nuint wParam, nint lParam, nuint id, nint data)
   {
      const uint PowerBroadcast = 0x0218;
      const uint ResumeAutomatic = 0x0012;
      const uint DestroyWindow = 0x0082;
      if(message == PowerBroadcast && wParam == ResumeAutomatic)
      {
         try
         {
            if(GCHandle.FromIntPtr(data).Target is MainWindow { _sessionEnded: false } player)
            {
               player.InterruptOutput("Wake");
            }
         }
         catch(Exception error)
         {
            ((App)Application.Current).Activity.Error("Unable to interrupt audio on wake.", error);
         }
      }
      else if(message == DestroyWindow)
      {
         // WM_NCDESTROY is the window's final message. No callback may retain the managed owner.
         _ = RemoveWindowSubclass(window, &ObservePowerMessage, id);
         GCHandle.FromIntPtr(data).Free();
      }
      return DefSubclassProc(window, message, wParam, lParam);
   }



   /// <summary>Install the window callback that receives power notifications.</summary>
   [LibraryImport("comctl32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static unsafe partial int SetWindowSubclass(nint window, delegate* unmanaged<nint, uint, nuint, nint, nuint, nint, nint> callback, nuint id, nint data);



   /// <summary>Remove the same callback before the window handle expires.</summary>
   [LibraryImport("comctl32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static unsafe partial int RemoveWindowSubclass(nint window, delegate* unmanaged<nint, uint, nuint, nint, nuint, nint, nint> callback, nuint id);



   /// <summary>Forward unhandled messages through the subclass chain.</summary>
   [LibraryImport("comctl32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);
}
