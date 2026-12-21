/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;
using Microsoft.UI.Dispatching;
using Velopack;


namespace Unda22;

/// <summary>Let the per-user installer handle its hooks before creating a XAML apartment.</summary>
public static class Program
{
   /// <summary>Resolve build identity once for all windows.</summary>
   internal static PlayerBuild Build { get; } = new(typeof(Program).Assembly);



   /// <summary>Use a separate process, tray and data directory for each release channel.</summary>
   internal static AppInfo Product => Build.Product;



   /// <summary>A second launch signals the existing window. It never starts another performance.</summary>
   [STAThread]
   private static void Main()
   {
      // A staged download never implies permission to install on the next launch.
      VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
      using var activation = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\KofTwentyTwo.{Product.Id}.Player", out bool first);
      if(!first)
      {
         activation.Set();
         return;
      }

      WinRT.ComWrappersSupport.InitializeComWrappers();
      Microsoft.UI.Xaml.Application.Start(parameters =>
      {
         SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
         _ = new App(activation);
      });
   }
}
