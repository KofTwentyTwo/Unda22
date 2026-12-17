/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Globalization;
using Xunit.Abstractions;


namespace Unda22.UiTests;

/// <summary>Exercise the linked player layout in the private WinUI host without changing global text or display settings.</summary>
[Collection("Player desktop")]
public sealed class LayoutTests(ITestOutputHelper output)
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
      Run(width, percent, "layout");
   }



   /// <summary>Resize one live visual tree through tall, narrow, short, wide and full display bounds.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void ResizePlayerContinuously() => Run(560, 100, "resize");



   /// <summary>Require every scene in the final composed window after changing placement, size and style.</summary>
   [Fact]
   [Trait("Category", "Composition")]
   public void FitsComposedVisuals()
   {
      string[] results = Measure(913, 100, "composition");
      string[] placements = ["player", "portrait", "compact", "wide", "surface", "vertical"];
      string[] styles = ["spectrum", "vu", "eclipse"];
      string[] expected = [.. placements.SelectMany(place => styles.Select(style => $"{place}-{style}"))];
      Assert.Equal(expected, results.Select(line => line.Split(' ')[0]), StringComparer.Ordinal);
      foreach(string line in results)
      {
         output.WriteLine(line);
      }
   }



   [Fact]
   [Trait("Category", "Composition")]
   public void ShowsBrandedOverlays()
   {
      string[] expected = ["splash", "about", "devices", "fallback", "skip"];
      Assert.Equal(expected, Measure(560, 100, "overlay"));
      DirectoryInfo root = Directory.CreateTempSubdirectory("unda22-overlay-");
      try
      {
         string copy = LaunchTests.IncompleteCopy(Host(), root, "Unda22.Graphics.dll");
         Assert.Equal("no graphics", Assert.Single(Measure(560, 100, "overlay", copy)));
      }
      finally
      {
         root.Delete(recursive: true);
      }
   }



   private static void Run(int width, int percent, string scenario)
   {
      string[] expected = ["Mode", "Move", "Mute", "Performance", "Quality", "Quit", "Settings", "Status", "Stay",
         "Transport", "Visuals", "Volume", "VolumeReadout"];
      Assert.Equal(expected, Measure(width, percent, scenario));
   }



   private static string Host() => Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST") ?? throw new InvalidOperationException("No layout host.");



   private static string[] Measure(int width, int percent, string scenario, string? executable = null)
   {
      string exe = executable ?? Host();
      string path = Path.GetTempFileName();
      var start = new ProcessStartInfo(exe)
      {
         ArgumentList = { width.ToString(CultureInfo.InvariantCulture), percent.ToString(CultureInfo.InvariantCulture), path, scenario },
      };
      try
      {
         using Process process = Process.Start(start) ?? throw new InvalidOperationException("No layout process.");
         if(!process.WaitForExit(45000))
         {
            process.Kill();
            process.WaitForExit(5000);
            Assert.Fail("Layout measurement timed out.");
         }
         Assert.True(process.ExitCode == 0, File.ReadAllText(path));
         return File.ReadAllLines(path);
      }
      finally
      {
         File.Delete(path);
      }
   }
}
