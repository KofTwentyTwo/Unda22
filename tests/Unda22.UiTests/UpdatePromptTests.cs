/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;


namespace Unda22.UiTests;

/// <summary>Drive the shipping dialog with inert responses. Never type into a user's foreground window.</summary>
[Collection("Player desktop")]
public sealed class UpdatePromptTests
{
   /// <summary>Require separate approval for each consequential action.</summary>
   [Theory]
   [Trait("Category", "Prompt")]
   [InlineData("cancel")]
   [InlineData("failure")]
   [InlineData("unavailable")]
   [InlineData("conflict")]
   [InlineData("current")]
   [InlineData("decline")]
   [InlineData("interrupt")]
   [InlineData("later")]
   [InlineData("close")]
   [InlineData("launchFailure")]
   [InlineData("restart")]
   [InlineData("readyRestart")]
   [InlineData("readyLater")]
   [InlineData("enable")]
   [InlineData("disable")]
   [InlineData("cancelOptions")]
   public void RequiresEachExplicitDecision(string scenario)
   {
      string exe = Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST") ?? throw new InvalidOperationException("No dialog host.");
      using Process host = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { scenario } }) ?? throw new InvalidOperationException("No dialog process.");
      try
      {
         using var automation = new UIA3Automation();
         using var app = Application.Attach(host.Id);
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(12)) ?? throw new InvalidOperationException("No dialog window.");
         if(scenario is "enable" or "disable" or "cancelOptions")
         {
            _ = Named(window, "Automatic update checks");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("ListenerToken")));
            string choice = scenario switch { "enable" => "Turn on", "disable" => "Turn off", _ => "Cancel" };
            Named(window, choice).AsButton().Invoke();
         }
         else if(scenario is "cancel")
         {
            _ = Named(window, "Checking for updates…");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("ListenerToken")));
            Named(window, "Cancel").AsButton().Invoke();
         }
         else
         {
            Respond(window, scenario);
         }

         Assert.True(host.WaitForExit(8000));
         Assert.Equal(0, host.ExitCode);
      }
      finally
      {
         if(!host.HasExited)
         {
            host.Kill();
            host.WaitForExit(5000);
         }
      }
   }



   /// <summary>Drive the intended dialog action through automation.</summary>
   private static void Respond(Window window, string scenario)
   {
      if(scenario is "close")
      {
         return;
      }
      if(scenario is "conflict")
      {
         _ = Named(window, "Update needs a manual install");
         _ = Named(window, "A saved update doesn’t match this release. You can keep listening. Open Settings → Support for installer links, then quit Unda22 before installing.");
         Assert.Null(window.FindFirstDescendant(cf => cf.ByName("Download")));
         Assert.Null(window.FindFirstDescendant(cf => cf.ByName("Restart and install")));
         Named(window, "Done").AsButton().Invoke();
         return;
      }
      if(scenario is "failure" or "unavailable" or "current")
      {
         _ = Named(window, scenario is "current" ? "You’re up to date" : "Update unavailable");
         Assert.DoesNotContain(window.FindAllDescendants(), element =>
            (element.Properties.Name.ValueOrDefault ?? "").Contains("local-fixture", StringComparison.Ordinal));
         Named(window, "Done").AsButton().Invoke();
         return;
      }

      _ = Named(window, "Unda22 1.1.0");
      if(scenario is "readyRestart" or "readyLater")
      {
         Assert.Null(window.FindFirstDescendant(cf => cf.ByName("Download")));
         _ = Named(window, "Your update is ready. Restarting ends this session and saves your settings. Choose Later to install when you quit.");
         Named(window, scenario is "readyLater" ? "Later" : "Restart and install").AsButton().Invoke();
         return;
      }
      if(scenario is "decline")
      {
         Named(window, "Later").AsButton().Invoke();
         return;
      }

      Named(window, "Download").AsButton().Invoke();
      if(scenario is "interrupt")
      {
         _ = Named(window, "Downloading update… 20%");
         Named(window, "Cancel").AsButton().Invoke();
         return;
      }

      Button install = Named(window, "Restart and install").AsButton();
      (scenario is "later" ? Named(window, "Later").AsButton() : install).Invoke();
      if(scenario is "launchFailure")
      {
         _ = Named(window, "Updater couldn’t start");
         Assert.DoesNotContain(window.FindAllDescendants(), element =>
            (element.Properties.Name.ValueOrDefault ?? "").Contains("local-fixture", StringComparison.Ordinal));
         Named(window, "Done").AsButton().Invoke();
      }
   }



   /// <summary>Locate the control by its accessible name.</summary>
   private static AutomationElement Named(Window window, string name)
   {
      return Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName(name)), TimeSpan.FromSeconds(4)).Result
         ?? throw new InvalidOperationException($"Missing control {name}.");
   }
}
