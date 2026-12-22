/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Xunit.Abstractions;


namespace Unda22.UiTests;

/// <summary>Exercise the linked player layout in the private WinUI host without changing global text or display settings.</summary>
[Collection("Player desktop")]
public sealed class LayoutTests(ITestOutputHelper output)
{
   /// <summary>Verify text fits at each supported scale and width.</summary>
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
   public void ResizePlayerContinuously()
   {
      Run(560, 100, "resize");
      if(Environment.GetEnvironmentVariable("UNDA22_VOLUME_DRAG_TEST") is "1")
      {
         string[] measurements = Measure(560, 100, "drag");
         Assert.Equal(3, measurements.Length);
         Assert.StartsWith("560 ", measurements[0], StringComparison.Ordinal);
         Assert.StartsWith("340 ", measurements[1], StringComparison.Ordinal);
         Assert.InRange(int.Parse(measurements[2].Split(' ')[0], CultureInfo.InvariantCulture), 1200, 1440);
         foreach(string line in measurements)
         {
            output.WriteLine($"Volume drag at {line}");
         }
      }
   }



   /// <summary>Reopen one real flyout from the player and full-screen controls across text and size changes.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void FitsVisualChooser()
   {
      Assert.Equal(["tall", "compact", "large", "restored", "controls-normal", "controls-large", "controls-wide", "controls-restored"],
         Measure(320, 200, "picker"));
   }



   /// <summary>Later must remain a readable keyboard choice for a long Nightly build number.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void FitsUpdateConsent()
   {
      Assert.Equal(["download", "restart", "prepared"], Measure(340, 200, "consent"));
   }



   /// <summary>Require every scene in the final composed window after changing placement, size and style.</summary>
   [Fact]
   [Trait("Category", "Composition")]
   public void FitsComposedVisuals()
   {
      string[] results = Measure(913, 100, "composition");
      string[] placements = ["player", "portrait", "compact", "wide", "surface", "vertical", "uhd", "ultrawide"];
      string[] styles = ["spectrum", "vu", "eclipse"];
      string[] expected = [.. placements.SelectMany(place => styles.Select(style => $"{place}-{style}"))];
      Assert.Equal(expected, results.Select(line => line.Split(' ')[0]), StringComparer.Ordinal);
      foreach(string line in results)
      {
         output.WriteLine(line);
      }
   }



   /// <summary>Require a complete startup sequence and matching release labels on both overlays.</summary>
   [Fact]
   [Trait("Category", "Composition")]
   public void ShowsBrandedOverlays()
   {
      CheckOverlays(output, Measure(560, 100, "overlay"), ExpectedIdentity());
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



   /// <summary>Read the just-verified portable tree in a fresh process, independently of the expected release record.</summary>
   internal static void CheckUpdateOverlays(ITestOutputHelper log, string root, string release, string captures)
   {
      Assert.False(Directory.Exists(captures));
      Directory.CreateDirectory(captures);
      string[] results = Measure(560, 100, "overlay", rehearsal: (root, captures));
      CheckOverlays(log, results, ReleaseIdentity(Path.Combine(release, "files")));
      foreach(string name in new[] { "splash", "about" })
      {
         foreach(string size in new[] { "560x470", "340x360", "913x992", "1600x520" })
         {
            Assert.True(new FileInfo(Path.Combine(captures, $"{name}-{size}.png")).Length > 0);
         }
      }
   }



   /// <summary>Compare the measured overlays with the expected build identity.</summary>
   private static void CheckOverlays(ITestOutputHelper log, string[] results, (string Channel, string Label) identity)
   {
      Assert.True(results.Length >= 2, "The host must report both Splash and About.");
      log.WriteLine(results[0]);
      log.WriteLine(results[1]);
      Assert.Equal("Splash | " + identity.Label, results[0]);
      Assert.Equal($"ABOUT UNDA22  ·  {identity.Channel} | {identity.Label}", results[1]);
      Assert.Equal(["devices", "fallback", "skip", "pending", "pages", "expired"], results[2..]);
   }



   /// <summary>Represent the release details expected in the overlay.</summary>
   internal static (string Channel, string Label) ReleaseIdentity(string directory)
   {
      string record = Assert.Single(Directory.GetFiles(directory, "*.build.json"));
      using var document = JsonDocument.Parse(File.ReadAllBytes(record));
      JsonElement release = document.RootElement.GetProperty("release");
      string channel = release.GetProperty("Channel").GetString()!.ToUpperInvariant();
      string? version = release.GetProperty("Version").GetString();
      string revision = document.RootElement.GetProperty("revision").GetString()!;
      string? date = document.RootElement.GetProperty("publishDate").GetString();
      Assert.Matches("\\A[0-9a-f]{40}\\z", revision);
      Assert.True(DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
      return (channel, $"Version {version}  ·  Build {revision[..9]} | Published {date}");
   }



   /// <summary>Use the independent release record for a package and version resources for a local build.</summary>
   internal static (string Channel, string Label) ExpectedIdentity()
   {
      if(Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE") is { Length: > 0 } run)
      {
         return ReleaseIdentity(Path.Combine(run, "evidence"));
      }
      string[] parts = FileVersionInfo.GetVersionInfo(Host()).ProductVersion!.Split('+', 2);
      string hash = parts.Length > 1 ? parts[1][..Math.Min(9, parts[1].Length)] : "local";
      string localChannel = Distribution.Identity(parts[0]).Id switch
      {
         "unda22" => "STABLE",
         "unda22-dev" => "DEV",
         "unda22-nightly" => "NIGHTLY",
         _ => throw new InvalidOperationException("Unrecognized player channel."),
      };
      return (localChannel, $"Version {parts[0]}  ·  Build {hash} | Unpublished");
   }



   /// <summary>Require one dialog at a time, even if Windows returns from a link while checking for updates.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void KeepsHelpAndUpdatesSeparate()
   {
      const string Repository = "https://git.kof22.com/KofTwentyTwo/Unda22";
      const string Support = Repository + "/src/branch/main/docs/Windows-player.md";
      string[] expected = [Support, Repository + "/issues", Repository + "/issues/new", "saved", "guide", Support, Repository + "/issues",
         Repository + "/issues/new", "update owns dialog", Support, "released"];
      Assert.Equal(expected, Measure(560, 100, "help"));
      if(Environment.GetEnvironmentVariable("UNDA22_HOVER_TEST") is "1")
      {
         string[] measurements = Measure(560, 100, "hover");
         string[] labels = ["Heading", "Flow", "Tempo", "KeyLabel", "ElapsedTime", "QualityLabel"];
         Assert.Equal(new[] { 560, 340 }.SelectMany(width => labels.Select(label => $"{width} {label}")),
            measurements.Select(line => line.Split(" · ", StringSplitOptions.None)[0]), StringComparer.Ordinal);
         foreach(string result in measurements)
         {
            output.WriteLine($"Pointer at {result}");
         }
      }
   }



   /// <summary>Quit releases playback before an update can delay exit. A normal close keeps listening.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void StopsPlaybackBeforeUpdateHandoff()
   {
      Assert.Equal(["stopped before handoff"], Measure(560, 100, "staged"));
      Assert.Equal(["download canceled"], Measure(560, 100, "downloading"));
   }



   /// <summary>Verify launch preferences and startup consent survive rejected writes and recover.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void RecoversPreferencesAfterLock()
   {
      Assert.Equal(["rate recovered", "consent recovered"], Measure(560, 100, "preferences"));
   }



   /// <summary>Start paused, then remove each real native component in an isolated copy and compare the bound controls.</summary>
   [Fact]
   [Trait("Category", "Prompt")]
   public void ShowsAudioRecovery()
   {
      string[] ready = ["Ready", "Source 96 kHz  ·  32-bit float stereo", "Visible", "Transport", "Mute", "Volume",
         "Stay", "Move", "Visuals", "Settings", "Quit"];
      Assert.Equal(ready, Measure(560, 100, "audio"));
      foreach(string missing in new[] { "unda22_player.dll", "unda22_engine.dll" })
      {
         DirectoryInfo root = Directory.CreateTempSubdirectory("unda22-audio-");
         try
         {
            string copy = LaunchTests.IncompleteCopy(Host(), root, missing);
            string[] actual = Measure(560, 100, "audio", copy);
            Assert.Contains("Reinstall Unda22", actual[0], StringComparison.Ordinal);
            string[] recovery = ["Audio engine unavailable", "Collapsed", "Settings", "Quit"];
            Assert.Equal(recovery, actual[1..]);
            Assert.Equal(actual, Measure(320, 100, "audio", copy));
         }
         finally
         {
            root.Delete(recursive: true);
         }
      }
   }



   /// <summary>Exercise one layout scenario through the isolated host.</summary>
   private static void Run(int width, int percent, string scenario)
   {
      string[] expected = ["Elapsed", "Mode", "Move", "Mute", "Performance", "Quality", "Quit", "Settings", "Status", "Stay",
         "Transport", "Visuals", "Volume", "VolumeReadout"];
      Assert.Equal(expected, Measure(width, percent, scenario));
   }



   /// <summary>Locate the exact prompt host supplied by the test runner.</summary>
   private static string Host() => Environment.GetEnvironmentVariable("UNDA22_PROMPT_HOST") ?? throw new InvalidOperationException("No layout host.");



   /// <summary>Read measurements from a fresh host process for each scenario.</summary>
   private static string[] Measure(int width, int percent, string scenario, string? executable = null,
      (string Root, string Captures)? rehearsal = null)
   {
      string exe = executable ?? Host();
      string path = Path.GetTempFileName();
      var start = new ProcessStartInfo(exe)
      {
         ArgumentList = { width.ToString(CultureInfo.InvariantCulture), percent.ToString(CultureInfo.InvariantCulture), path, scenario },
      };
      try
      {
         if(rehearsal is { } copy)
         {
            start.Environment["UNDA22_TEST_PACKAGE"] = copy.Root;
            start.Environment["UNDA22_CAPTURE_DIR"] = copy.Captures;
         }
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
