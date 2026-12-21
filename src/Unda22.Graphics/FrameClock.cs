/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;


namespace Unda22.Graphics;

/// <summary>Sleep until the next scene deadline without changing system-wide timer resolution.</summary>
internal sealed partial class FrameClock : WaitHandle
{
   /// <summary>Request precise deadlines from the Windows timer.</summary>
   private const uint HighResolution = 2;



   /// <summary>Request only wait and timer modification access.</summary>
   private const uint SynchronizeAndModify = 0x00100002;



   /// <summary>Wake on either cancellation or the frame timer.</summary>
   private readonly WaitHandle[] _wait;



   /// <summary>Next scheduled frame in clock units.</summary>
   private long _deadline;



   /// <summary>Own one high-resolution synchronization timer for this rendering thread.</summary>
   internal FrameClock(CancellationToken token)
   {
      _wait = [token.WaitHandle, this];
      SafeWaitHandle = CreateWaitableTimerExW(0, 0, HighResolution, SynchronizeAndModify);
      if(SafeWaitHandle.IsInvalid)
      {
         throw new Win32Exception(Marshal.GetLastPInvokeError());
      }
      _deadline = Stopwatch.GetTimestamp();
   }



   /// <summary>Keep the original cadence across small wake-up delays. Drop missed deadlines without spinning.</summary>
   internal void WaitForNext(int rate)
   {
      long now = Stopwatch.GetTimestamp();
      _deadline += Stopwatch.Frequency / rate;
      if(_deadline <= now)
      {
         _deadline = now;
         return;
      }
      long relative = -Math.Max(1, Stopwatch.GetElapsedTime(now, _deadline).Ticks);
      if(SetWaitableTimer(SafeWaitHandle, in relative, 0, 0, 0, 0) == 0)
      {
         throw new Win32Exception(Marshal.GetLastPInvokeError());
      }
      WaitAny(_wait);
   }



   /// <summary>Create an anonymous timer with only wait and set access.</summary>
   [LibraryImport("kernel32.dll", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);



   /// <summary>Schedule one relative wait in units of 100 nanoseconds.</summary>
   [LibraryImport("kernel32.dll", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetWaitableTimer(SafeWaitHandle timer, in long due, int period, nint callback, nint state, int resume);
}
