/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Unda22.Core;
using Vortice.Direct3D;
using Xunit.Abstractions;


namespace Unda22.Graphics.Tests;

/// <summary>Render the opening score and observe the shipping shader on identical clocks with and without musical events.</summary>
public sealed partial class EclipseScoreTests(ITestOutputHelper output)
{
   /// <summary>Match UNDA22_ABI_VERSION from include/unda22/engine.h.</summary>
   private const uint EngineAbi = 3;



   /// <summary>Horizontal resolution of the shader fixture.</summary>
   private const int Width = 1280;



   /// <summary>Vertical resolution of the shader fixture.</summary>
   private const int Height = 720;



   /// <summary>Sample the score every 25 ms at either source rate.</summary>
   private const int ObservationsPerSecond = 40;



   /// <summary>Load the engine next to the test host.</summary>
   private const string Library = "unda22_engine.dll";



   /// <summary>Limit native resolution to approved locations.</summary>
   private const DllImportSearchPath Search = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32;



   /// <summary>At the first rest, the projected light should agree with the actual native score on the physical adapter.</summary>
   [HardwareTheory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   [Trait("Category", "Hardware")]
   public void OpeningRestMatchesThePredictedTail(uint rate)
   {
      string folder = Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR")
         ?? throw new InvalidOperationException("Set UNDA22_CAPTURE_DIR for the hardware test.");
      Assert.Equal(0, Create(EngineAbi, out nint engine));
      try
      {
         Assert.Equal(0, StartRate(engine, 22, new RenderRate(rate)));
         uint tick = rate / 8;
         float[] buffer = new float[tick * 2];
         Assert.Equal(0, Render(engine, buffer, (nuint)buffer.Length, rate / 10));
         var note = new PlaybackInfo { SourceRate = rate, Position = rate / 10, MusicalEvent = LastEvent(engine) };
         Assert.NotEqual(0u, note.MusicalEvent & 0xff00);
         var motion = new SceneMotion();
         SceneFrame first = motion.Sample(note, Width, Height, false);
         SceneFrame predicted = motion.SampleAt(note, note.Position + tick, Width, Height, false);

         Assert.Equal(0, Render(engine, buffer, (nuint)buffer.Length, tick));
         PlaybackInfo rest = note with { Position = note.Position + tick, MusicalEvent = LastEvent(engine) };
         Assert.Equal(0u, rest.MusicalEvent & 0xff00);
         var reference = new SceneMotion();
         reference.Sample(note, Width, Height, false);
         SceneFrame actual = reference.Sample(rest, Width, Height, false);
         Assert.Equal(actual.Seconds, predicted.Seconds);
         Assert.Equal(actual.Pluck, predicted.Pluck, 5);
         Assert.True(actual.Pluck < first.Pluck);

         byte[] expected = BlueHour.Capture(actual, DriverType.Hardware);
         byte[] projected = BlueHour.Capture(predicted, DriverType.Hardware);
         byte[] repeated = BlueHour.Capture(actual with { Pluck = first.Pluck }, DriverType.Hardware);
         int error = Difference(expected, projected, 0, Height);
         int excess = Difference(expected, repeated, 0, Height);
         output.WriteLine($"Opening rest at {rate} Hz, prediction changed {error} pixels, repeated note changed {excess}.");
         Assert.True(error < Width * Height / 1000);
         Assert.True(excess > Width * Height / 100);
         Save(folder, $"rest-{rate}", expected);
         Save(folder, $"projected-{rate}", projected);
         Save(folder, $"repeated-{rate}", repeated);
      }
      finally
      {
         Assert.Equal(0, Destroy(ref engine));
      }
   }



   /// <summary>Draw the native 96 kHz master, including peak holds, on the real adapter.</summary>
   [HardwareTheory]
   [InlineData(22UL)]
   [Trait("Category", "Hardware")]
   public void SpectrumFromMaster(ulong seed)
   {
      string folder = Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR")
         ?? throw new InvalidOperationException("Set UNDA22_CAPTURE_DIR for the hardware test.");
      Assert.Equal(0, Create(EngineAbi, out nint engine));
      try
      {
         Assert.Equal(0, StartRate(engine, seed, new RenderRate(96000)));
         var meter = new SpectrumMeter(96000, false);
         var vu = new StereoVu(96000, false);
         System.Numerics.Vector2 reading = default;
         SpectrumLevels levels = default;
         for(int step = 1; step <= 192; ++step)
         {
            Assert.Equal(0, Render(engine, meter.Samples, (nuint)meter.Samples.Length, 8192));
            levels = meter.Analyze((ulong)step * 8192);
            meter.Samples[^vu.Samples.Length..].CopyTo(vu.Samples);
            reading = vu.Analyze((ulong)step * 8192);
         }
         Assert.True(Enumerable.Range(0, 24).Count(band => meter.Level(band) > 0.05f) >= 8);
         var frame = new SceneFrame(Width, Height, 0, 0, 0, 0, 0, 0, 0) { Meter = System.Numerics.Vector3.UnitX, Bands = levels };
         byte[] image = BlueHour.Capture(frame, DriverType.Hardware);
         Save(folder, "meter", image);
         Assert.True(reading.X > 0.05f && reading.Y > 0.05f);
         SceneFrame dials = frame with { Meter = new System.Numerics.Vector3(2, reading.X, reading.Y), Bands = default };
         Save(folder, "stereo-vu", BlueHour.Capture(dials, DriverType.Hardware));
         Assert.True(image.Where((_, index) => index % 4 == 2).Count(channel => channel > 200) > 10000);
      }
      finally
      {
         Assert.Equal(0, Destroy(ref engine));
      }
   }



   /// <summary>Cover all 360 opening bars at the player's 25 ms observation cadence without opening an audio device.</summary>
   [HardwareTheory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   [Trait("Category", "Hardware")]
   public void FollowsOpeningScore(uint rate)
   {
      string folder = Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR")
         ?? throw new InvalidOperationException("Set UNDA22_CAPTURE_DIR for the hardware test.");
      Assert.Equal(0, Create(EngineAbi, out nint engine));
      try
      {
         Assert.Equal(0, StartRate(engine, 22, new RenderRate(rate)));
         ObserveOpening(engine, folder, rate);
      }
      finally
      {
         Assert.Equal(0, Destroy(ref engine));
      }
   }



   /// <summary>Observe continuous envelopes. The control follows the same sample positions and receives no notes.</summary>
   private void ObserveOpening(nint engine, string folder, uint rate)
   {
      var score = new SceneMotion();
      var clock = new SceneMotion();
      uint block = rate / ObservationsPerSecond;
      float[] buffer = new float[block * 2];
      string suffix = rate == 48000 ? "" : $"-{rate}";
      for(int step = 1; step <= 720 * ObservationsPerSecond; ++step)
      {
         Assert.Equal(0, Render(engine, buffer, (nuint)buffer.Length, block));
         var info = new PlaybackInfo { Position = (ulong)step * block, SourceRate = rate, MusicalEvent = LastEvent(engine) };
         SceneFrame frame = score.Sample(info, Width, Height, reduced: false);
         SceneFrame control = clock.Sample(info with { MusicalEvent = 0 }, Width, Height, reduced: false);
         Assert.Equal(step / (float)ObservationsPerSecond, frame.Seconds);
         Assert.Equal(frame.Seconds, control.Seconds);
         Assert.InRange(control.Arc, 0.179f, 0.181f);
         switch(step)
         {
            case 1:
               Assert.InRange(frame.Bass, 0.85f, 0.87f);
               Isolate("kick", Compare(folder, "kick" + suffix, frame, control), frame with { Bass = 0 }, water: true);
               break;
            case 16 * ObservationsPerSecond + 1:
               Assert.InRange(frame.Arc, 0.18f, 0.21f);
               Assert.Equal(0f, frame.Lead);
               Compare(folder, "quiet" + suffix, frame, control);
               break;
            case 480 * ObservationsPerSecond + 1:
               Assert.InRange(frame.Arc, 0.80f, 0.85f);
               Compare(folder, "build" + suffix, frame, control);
               break;
            case 540 * ObservationsPerSecond + 1:
               Assert.InRange(frame.Arc, 0.91f, 0.95f);
               Assert.InRange(frame.Lead, 0.9f, 1f);
               CheckChannels(frame, Compare(folder, "resolution" + suffix, frame, control));
               break;
            case 718 * ObservationsPerSecond + 1:
               Assert.InRange(frame.Arc, 0.26f, 0.33f);
               Assert.True(frame.Afterglow > frame.Arc);
               Compare(folder, "release" + suffix, frame, control);
               break;
         }
      }
      output.WriteLine($"Opening at {rate} Hz - {720 * ObservationsPerSecond} observations over {720 * rate} frames");
   }



   /// <summary>Keep paired evidence from the real embedded shader, including the exact clock-only control.</summary>
   private byte[] Compare(string folder, string name, SceneFrame frame, SceneFrame control)
   {
      byte[] actual = BlueHour.Capture(frame, DriverType.Hardware);
      byte[] baseline = BlueHour.Capture(control, DriverType.Hardware);
      int changed = Difference(actual, baseline, 0, Height);
      Assert.True(changed > Width * Height / 100, $"Too few responsive pixels in {name}: {changed}.");
      Save(folder, name, actual);
      Save(folder, name + "-clock", baseline);
      output.WriteLine(FormattableString.Invariant($"Score {name} {frame.Seconds:F3} s, arc {frame.Arc:F4}, {changed} changed pixels"));
      return actual;
   }



   /// <summary>Change only one input. A water-only effect must leave the sky alone and vice versa.</summary>
   private void CheckChannels(SceneFrame frame, byte[] original)
   {
      Isolate("bass", original, frame with { Bass = 0 }, water: true);
      Isolate("afterglow", original, frame with { Afterglow = 0 }, water: true);
      Isolate("pluck", original, frame with { Pluck = 0 }, water: false);
      Isolate("lead", original, frame with { Lead = 0 }, water: false);
      foreach(SceneFrame altered in new[] { frame with { Harmonic = 0 }, frame with { Arc = 0 } })
      {
         byte[] image = BlueHour.Capture(altered, DriverType.Hardware);
         Assert.True(Difference(original, image, 0, Height / 2) > 1000);
         Assert.True(Difference(original, image, 3 * Height / 4, Height) > 100);
      }
   }



   /// <summary>Ignore the horizon strip where both regions meet.</summary>
   private void Isolate(string input, byte[] original, SceneFrame altered, bool water)
   {
      byte[] image = BlueHour.Capture(altered, DriverType.Hardware);
      int sky = Difference(original, image, 0, Height / 2);
      int lake = Difference(original, image, 3 * Height / 4, Height);
      output.WriteLine($"Isolated {input} - sky {sky}, water {lake}");
      Assert.Equal(0, water ? sky : lake);
      Assert.True((water ? lake : sky) > 100, $"Missing shader response to {input}.");
   }



   /// <summary>Count changed BGRA pixels without comparing different time samples.</summary>
   private static int Difference(byte[] original, byte[] image, int start, int end)
   {
      ReadOnlySpan<uint> a = MemoryMarshal.Cast<byte, uint>(original);
      ReadOnlySpan<uint> b = MemoryMarshal.Cast<byte, uint>(image);
      int count = 0;
      for(int index = start * Width; index < end * Width; ++index)
      {
         if(a[index] != b[index])
         {
            ++count;
         }
      }
      return count;
   }



   /// <summary>Do not silently replace a previous run's reference frame.</summary>
   private void Save(string folder, string name, byte[] image)
   {
      string file = "score-" + name + ".bgra";
      using var stream = new FileStream(Path.Combine(folder, file), FileMode.CreateNew, FileAccess.Write);
      stream.Write(image);
      output.WriteLine($"Capture {file} {Convert.ToHexString(SHA256.HashData(image))}");
   }



   /// <summary>Open the real engine with the ABI understood by this test.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_create")]
   [DefaultDllImportSearchPaths(Search)]
   private static partial int Create(uint version, out nint engine);



   /// <summary>Match the native rate argument without implicit conversions.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private readonly record struct RenderRate(uint Hertz);



   /// <summary>Select the source rate before rendering the seeded score.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_start_rate")]
   [DefaultDllImportSearchPaths(Search)]
   private static partial int StartRate(nint engine, ulong seed, RenderRate rate);



   /// <summary>Fill a bounded buffer without opening an audio endpoint.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_render")]
   [DefaultDllImportSearchPaths(Search)]
   private static partial int Render(nint engine, Span<float> buffer, nuint capacity, uint frames);



   /// <summary>Read the cue for the final rendered subdivision.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_event")]
   [DefaultDllImportSearchPaths(Search)]
   private static partial uint LastEvent(nint engine);



   /// <summary>Release the native owner even if a frame assertion fails.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_destroy")]
   [DefaultDllImportSearchPaths(Search)]
   private static partial int Destroy(ref nint engine);
}
