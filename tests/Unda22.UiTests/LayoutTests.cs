/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Globalization;


namespace Unda22.UiTests;

/// <summary>Exercise the linked player layout in the private WinUI host without changing global text or display settings.</summary>
[Collection("Player desktop")]
public sealed class LayoutTests
{
   [Theory]
   [Trait("Category", "Prompt")]
   [InlineData(320, 100)]
   [InlineData(320, 200)]
   [InlineData(340, 125)]
   [InlineData(440, 200)]
   [InlineData(460, 150)]
   [InlineData(640, 200)]
   [InlineData(1440, 100)]
   [InlineData(2048, 125)]
   public void FitsPlayerText(int width, int percent)
   {
      string exe = Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST") ?? throw new InvalidOperationException("No layout host.");
      string path = Path.GetTempFileName();
      var start = new ProcessStartInfo(exe)
      {
         ArgumentList = { width.ToString(CultureInfo.InvariantCulture), percent.ToString(CultureInfo.InvariantCulture), path, "layout" },
      };
      try
      {
         using Process process = Process.Start(start) ?? throw new InvalidOperationException("No layout process.");
         if(!process.WaitForExit(15000))
         {
            process.Kill();
            process.WaitForExit(5000);
            Assert.Fail("Layout measurement timed out.");
         }
         Assert.True(process.ExitCode == 0, File.ReadAllText(path));
         string[] expected = ["Mode", "Move", "Mute", "Performance", "Quality", "Quit", "Settings", "Status", "Stay",
            "Transport", "Visuals", "Volume", "VolumeReadout"];
         Assert.Equal(expected, File.ReadAllLines(path));
      }
      finally
      {
         File.Delete(path);
      }
   }
}
