/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit.Abstractions;


namespace Unda22.UiTests;

/// <summary>Measure successive presentations and real submitted samples on the isolated application.</summary>
internal sealed partial class PresentationProbe(string profile, ITestOutputHelper output)
{
   /// <summary>Identify performance entries in the local activity log.</summary>
   private const string Marker = "[INFO] Performance ";



   /// <summary>Sample presentation activity without changing the scene.</summary>
   private readonly record struct Sample(long Milliseconds, long Frames, long Draws, long Underruns, long Late, string State, int Width, int Height, int Target);



   /// <summary>Temporarily hide only the test process's full-screen surface. Never synthesize global input.</summary>
   internal async Task HideAndRestore(nint handle)
   {
      await Measure("visible", 3500);
      Assert.NotEqual(0, handle);
      Assert.NotEqual(0, ShowWindowAsync(handle, 0));
      try
      {
         await Measure("hidden", 1200);
      }
      finally
      {
         Assert.NotEqual(0, ShowWindowAsync(handle, 4));
      }
      await Measure("visible", 1200);
   }



   /// <summary>Cover the presentation with the test player's own opaque window, then uncover it.</summary>
   internal async Task CoverAndRestore(Window player, Window scene)
   {
      nint handle = player.Properties.NativeWindowHandle.Value;
      Rectangle original = player.BoundingRectangle;
      Rectangle bounds = scene.BoundingRectangle;
      const uint NoActivate = 0x10;
      const int Border = 32;
      Assert.NotEqual(0, handle);
      Assert.NotEqual(0, SetWindowPos(handle, 0, bounds.X, bounds.Y,
         bounds.Width + 2 * Border, bounds.Height + 2 * Border, NoActivate));
      try
      {
         // Windows limits the maximum tracking size. Center the actual frame, including invisible borders.
         Rectangle resized = player.BoundingRectangle;
         int x = bounds.X - ((resized.Width - bounds.Width) / 2);
         int y = bounds.Y - ((resized.Height - bounds.Height) / 2);
         Assert.NotEqual(0, SetWindowPos(handle, 0, x, y, resized.Width, resized.Height, NoActivate));
         await Measure("covered", 1200);
      }
      finally
      {
         Assert.NotEqual(0, SetWindowPos(handle, scene.Properties.NativeWindowHandle.Value,
            original.X, original.Y, original.Width, original.Height, NoActivate));
      }
      await Measure("visible", 1200);
   }



   /// <summary>Keep advancing through tray playback without a graphics worker.</summary>
   internal async Task VerifyTray() => await Measure("tray", 1200);



   /// <summary>The application-wide counter must stay flat after the overlay closes.</summary>
   internal async Task VerifyAudioOnly() => await Measure("off", 1200);



   /// <summary>A visible surface has presented its own frame. An unchanged, silent player must then stop drawing.</summary>
   internal long VerifyQuietSurface(bool active, long previousDraws = 0)
   {
      long after = Environment.TickCount64;
      string state = active ? "visible" : "off";
      Sample? first = null;
      bool observed = Retry.WhileFalse(() =>
      {
         if(Latest() is not { } sample || sample.Milliseconds <= after)
         {
            return false;
         }
         after = sample.Milliseconds;
         Assert.Equal(0, sample.Frames);
         // The same surface stays visible while the worker picks up a new style.
         if(!string.Equals(sample.State, state, StringComparison.Ordinal) || (active && sample.Draws <= previousDraws))
         {
            first = null;
            return false;
         }
         if(first is not { } start || start.Width != sample.Width || start.Height != sample.Height)
         {
            first = sample;
            return false;
         }
         if(active)
         {
            Assert.True(sample.Width > 0 && sample.Height > 0);
         }
         else
         {
            Assert.Equal((0, 0, previousDraws), (sample.Width, sample.Height, sample.Draws));
         }
         Assert.Equal(start.Draws, sample.Draws);
         output.WriteLine($"Quiet player {state} {sample.Width}x{sample.Height}, {sample.Draws} total presents, idle, {sample.Frames} audio frames");
         return true;
      }, TimeSpan.FromSeconds(7)).Success;
      Assert.True(observed, $"Expected a quiet {state} player. Last observation {Latest()}.");
      return first!.Value.Draws;
   }



   /// <summary>Require the original audio clock to advance through a failed attempt to start the optional scene.</summary>
   internal async Task VerifyGraphicsFailure(Action tryVisuals)
   {
      await VerifyAudioOnly();
      Sample first = Latest() ?? throw new InvalidOperationException("Missing initial playback observation.");
      tryVisuals();
      await Measure("off", 1200, first.Frames);
      Sample last = Latest() ?? throw new InvalidOperationException("Missing playback observation after graphics failure.");
      double seconds = (last.Milliseconds - first.Milliseconds) / 1000.0;
      Assert.Equal(0, last.Draws);
      Assert.Equal(0, last.Underruns);
      Assert.Equal(0, last.Late);
      Assert.InRange((last.Frames - first.Frames) / seconds, 91000, 101000);
      output.WriteLine(FormattableString.Invariant($"Audio across failure {seconds:F3} s, {last.Frames - first.Frames} frames, {last.Draws} presents, {last.Underruns} underruns, {last.Late} late renders"));
   }



   /// <summary>Require a new sequence of displayed frames after the display list is rebuilt.</summary>
   internal Task<long> VerifyReopenedDisplay() => Measure("visible", 1200);



   /// <summary>Verify the listener's position remains fixed beyond the resume notification.</summary>
   internal Task<long> VerifySuspended(long position) => Measure("off", 1200, position, paused: true);



   /// <summary>Observe one full second of fixed source frames after the pause ramp settles, with the main window hidden.</summary>
   internal long FrozenTrayPosition(int rate, Func<TimeSpan> readClock)
   {
      long after = Environment.TickCount64 + 100;
      Sample? first = null;
      bool stopped = Retry.WhileFalse(() =>
      {
         if(Latest() is not { } sample || sample.Milliseconds <= after)
         {
            return false;
         }
         after = sample.Milliseconds;
         Assert.Equal("tray", sample.State);
         Assert.Equal(0, sample.Draws);
         Assert.Equal(0, sample.Underruns);
         Assert.True(sample.Frames > 0);
         first ??= sample;
         Assert.Equal(first.Value.Frames, sample.Frames);
         Assert.Equal(TimeSpan.FromSeconds(sample.Frames / rate), readClock());
         return sample.Milliseconds - first.Value.Milliseconds >= 1000;
      }, TimeSpan.FromSeconds(4)).Success;
      Assert.True(stopped, $"Tray playback did not stop. Last observation {Latest()}.");
      return first!.Value.Frames;
   }



   /// <summary>Require the original timeline to advance again following explicit Play.</summary>
   internal async Task<long> VerifyRecovery(string cause, long position)
   {
      long resumed = await Measure("off", 1200, position);
      output.WriteLine($"Recovery after {cause} paused at {position}, resumed through {resumed}");
      return resumed;
   }



   /// <summary>Read only the isolated profile's newest activity record, including across midnight.</summary>
   private Sample? Latest()
   {
      string folder = Path.Combine(profile, "logs");
      if(!Directory.Exists(folder))
      {
         return null;
      }
      string? file = Directory.EnumerateFiles(folder, "unda22-*.log").Max(StringComparer.Ordinal);
      if(file is null)
      {
         return null;
      }
      using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
      using var reader = new StreamReader(stream);
      string? row = reader.ReadToEnd().Split('\n').LastOrDefault(line => line.Contains(Marker, StringComparison.Ordinal));
      if(row is null)
      {
         return null;
      }
      string[] values = row[(row.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..].Trim().Split(',');
      Assert.Equal(9, values.Length);
      CultureInfo format = CultureInfo.InvariantCulture;
      return new Sample(long.Parse(values[0], format), long.Parse(values[1], format), long.Parse(values[2], format),
         long.Parse(values[3], format), long.Parse(values[4], format), values[5], int.Parse(values[6], format),
         int.Parse(values[7], format), int.Parse(values[8], format));
   }



   /// <summary>Bound the warmup, count actual presents and require continuous playback in every phase.</summary>
   private async Task<long> Measure(string state, int duration, long minimum = 0, bool paused = false)
   {
      var clock = Stopwatch.StartNew();
      Sample? first = null;
      long after = Latest()?.Milliseconds ?? 0;
      while(clock.Elapsed < TimeSpan.FromSeconds(12))
      {
         await Task.Delay(150);
         if(Latest() is not { } last || last.Milliseconds <= after)
         {
            continue;
         }
         after = last.Milliseconds;
         Assert.Equal(0, last.Underruns);
         if(!string.Equals(state, last.State, StringComparison.Ordinal))
         {
            first = null;
            continue;
         }
         Assert.True(last.Frames >= minimum, "The playhead moved backwards.");
         first ??= last;
         Sample start = first.Value;
         double elapsed = last.Milliseconds - start.Milliseconds;
         if(elapsed < duration)
         {
            continue;
         }
         double seconds = elapsed / 1000;
         long draws = last.Draws - start.Draws;
         double fps = draws / seconds;
         string phase = paused ? "paused" : state;
         output.WriteLine(FormattableString.Invariant($"Surface {phase} {last.Width}x{last.Height}, {seconds:F3} s, {draws} presents, {fps:F2} FPS, target {last.Target}, {last.Frames - start.Frames} frames, {last.Underruns} underruns, {last.Late} late renders"));
         if(paused)
         {
            Assert.Equal(start.Frames, last.Frames);
         }
         else
         {
            Assert.InRange((last.Frames - start.Frames) / seconds, 91000, 101000);
         }
         if(string.Equals(state, "visible", StringComparison.Ordinal))
         {
            Assert.True(last.Width > 0 && last.Height > 0);
            Assert.Contains(last.Target, new[] { 12, 30, 60 });
            Assert.True(fps >= last.Target * 0.90 && fps <= last.Target * 1.10, FormattableString.Invariant($"Measured {fps:F2} presents/s at target {last.Target}."));
         }
         else
         {
            Assert.Equal(0, draws);
         }
         return last.Frames;
      }
      throw new TimeoutException("No continuous " + state + " sample window. Last observation " + Latest());
   }



   /// <summary>Change the geometry and stacking order of this test player's own window.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);



   /// <summary>Request a visibility change without waiting on a foreign dispatcher.</summary>
   [LibraryImport("user32.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int ShowWindowAsync(nint window, int command);
}
