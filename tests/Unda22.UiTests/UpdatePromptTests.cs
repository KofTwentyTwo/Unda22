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
   [Theory]
   [Trait("Category", "Prompt")]
   [InlineData("cancel")]
   [InlineData("failure")]
   [InlineData("current")]
   [InlineData("decline")]
   [InlineData("interrupt")]
   [InlineData("later")]
   [InlineData("close")]
   [InlineData("launchFailure")]
   [InlineData("restart")]
   [InlineData("save")]
   [InlineData("forget")]
   [InlineData("saved")]
   public void RequiresEachExplicitDecision(string scenario)
   {
      string exe = Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST") ?? throw new InvalidOperationException("No dialog host.");
      using Process host = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { scenario } }) ?? throw new InvalidOperationException("No dialog process.");
      try
      {
         using var automation = new UIA3Automation();
         using var app = Application.Attach(host.Id);
         Window window = app.GetMainWindow(automation, TimeSpan.FromSeconds(12)) ?? throw new InvalidOperationException("No dialog window.");
         if(scenario is "saved")
         {
            _ = Named(window, "You’re up to date");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("ListenerToken")));
            Respond(window, "current");
         }
         else
         {
            EnterCredential(window, scenario);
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



   private static void EnterCredential(Window window, string scenario)
   {
      AutomationElement input = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ListenerToken")), TimeSpan.FromSeconds(5)).Result
         ?? throw new InvalidOperationException("No protected input.");
      Assert.True(input.Properties.IsPassword.Value);
      if(scenario is "forget")
      {
         Assert.False(Named(window, "Replace token").AsButton().IsEnabled);
         Named(window, "Turn off and forget").AsButton().Invoke();
         return;
      }

      Button check = Named(window, scenario is "save" ? "Save and enable" : "Check").AsButton();
      Assert.False(check.IsEnabled);
      if(scenario is "cancel")
      {
         Named(window, "Cancel").AsButton().Invoke();
      }
      else
      {
         using var signal = EventWaitHandle.OpenExisting($@"Local\Unda22.PromptHost.{window.Properties.ProcessId.Value}");
         Assert.True(signal.Set());
         Assert.True(Retry.WhileFalse(() => check.IsEnabled, TimeSpan.FromSeconds(3)).Success);
         check.Invoke();
         if(scenario is not "save")
         {
            Respond(window, scenario);
         }
      }
   }



   private static void Respond(Window window, string scenario)
   {
      if(scenario is "close")
      {
         return;
      }
      if(scenario is "failure" or "current")
      {
         _ = Named(window, scenario is "current" ? "You’re up to date" : "Update unavailable");
         Assert.DoesNotContain(window.FindAllDescendants(), element =>
            (element.Properties.Name.ValueOrDefault ?? "").Contains("local-fixture", StringComparison.Ordinal));
         Named(window, "Done").AsButton().Invoke();
         return;
      }

      _ = Named(window, "Unda22 1.1.0");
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



   private static AutomationElement Named(Window window, string name)
   {
      return Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByName(name)), TimeSpan.FromSeconds(4)).Result
         ?? throw new InvalidOperationException($"Missing control {name}.");
   }
}
