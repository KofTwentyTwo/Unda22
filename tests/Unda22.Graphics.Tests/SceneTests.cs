/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Unda22.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Xunit.Abstractions;


namespace Unda22.Graphics.Tests;

/// <summary>Compile the shipping shader and read back actual GPU pixels without showing a window.</summary>
public sealed class SceneTests(ITestOutputHelper output)
{
   /// <summary>Bind the results to the libraries that ran in this test host.</summary>
   [Fact]
   public void ReportsLoadedLibraries() => LibraryEvidence.Write(output, typeof(BlueHour).Assembly);



   /// <summary>Keep buffers aligned with the shader and reject deliberately invalid HLSL.</summary>
   [Fact]
   public void CompilerContract()
   {
      Assert.Equal(144, Marshal.SizeOf<SceneFrame>());
      Assert.Equal(144, System.Runtime.CompilerServices.Unsafe.SizeOf<SceneFrame>());
      string[] resources = typeof(BlueHour).Assembly.GetManifestResourceNames();
      Assert.Contains("Unda22.Graphics.BlueHour.vs.cso", resources, StringComparer.Ordinal);
      Assert.Contains("Unda22.Graphics.BlueHour.ps.cso", resources, StringComparer.Ordinal);
      Assert.DoesNotContain("Unda22.Graphics.BlueHour.hlsl", resources, StringComparer.Ordinal);
      AssertInvalidShader();
   }



   /// <summary>Bad shader input must fail with a diagnostic without executing invalid bytecode.</summary>
   private static void AssertInvalidShader()
   {
      SharpGen.Runtime.Result result = Compiler.Compile("not valid HLSL", "MainPS", "Broken.hlsl", "ps_5_0", out Blob? code, out Blob? errors);
      using(code)
      using(errors)
      {
         Assert.True(result.Failure);
         Assert.NotNull(errors);
      }
   }



   /// <summary>Hold a newly created D3D11 surface while the real endpoint plays, then lose that surface.</summary>
   [HardwareTheory]
   [InlineData(22UL)]
   [Trait("Category", "Hardware")]
   public async Task RejoinsAfterStalledDevice(ulong seed)
   {
      using var player = new PlayerViewModel(seed, 0);
      Assert.True(player.ToggleCommand.CanExecute(null));
      player.ToggleCommand.Execute(null);
      for(int i = 0; i < 120 && player.Snapshot.Active == 0; ++i)
      {
         await Task.Delay(50);
         player.Refresh();
      }
      Assert.NotEqual(0u, player.Snapshot.Active);
      var feed = new SceneFeed();
      feed.Publish(player.Snapshot);
      var bound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      using var release = new ManualResetEventSlim(false);
      const int Removed = unchecked((int)0x887A0005);
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
      var worker = Task.Run(() => BlueHour.Run(feed, 512, 288, false, surface =>
      {
         Assert.NotEqual(0, surface);
         bound.SetResult();
         release.Wait(timeout.Token);
         new SharpGen.Runtime.Result(Removed).CheckError();
      }, timeout.Token), timeout.Token);
      try
      {
         await Task.WhenAny(bound.Task, worker).WaitAsync(timeout.Token);
         Assert.True(bound.Task.IsCompletedSuccessfully);
         await VerifyContinuousAudio(player, feed);
      }
      finally
      {
         release.Set();
      }
      SharpGen.Runtime.SharpGenException error = await Assert.ThrowsAsync<SharpGen.Runtime.SharpGenException>(() => worker);
      Assert.Equal(Removed, error.ResultCode.Code);
      Assert.Equal(0, feed.Draws);
      player.Refresh();
      feed.Publish(player.Snapshot);
      var pass = new ScenePass(feed, 512, 288, reduced: false);
      pass.TryPresent(frame =>
      {
         float current = player.Snapshot.Position / 48000f;
         Assert.InRange(frame.Seconds, current - 0.001f, current + 0.041f);
         Assert.Equal(512 * 288 * 4, BlueHour.Capture(frame, DriverType.Hardware).Length);
      });
      Assert.Equal(1, feed.Draws);
      player.Refresh();
      Assert.Equal(0UL, player.Snapshot.Underruns);
   }



   /// <summary>Publish fresh snapshots through a shader error and a blocked rendering worker.</summary>
   private static async Task VerifyContinuousAudio(PlayerViewModel player, SceneFeed feed)
   {
      ulong before = player.Snapshot.Position;
      AssertInvalidShader();
      for(int i = 0; i < 12; ++i)
      {
         await Task.Delay(100);
         player.Refresh();
         Assert.Equal(PlaybackState.Playing, player.Snapshot.State);
         Assert.NotEqual(0u, player.Snapshot.Active);
         Assert.Equal(0UL, player.Snapshot.Underruns);
         feed.Publish(player.Snapshot);
      }
      Assert.True(player.Snapshot.Position > before + 48000);
   }



   /// <summary>Exercise the actual hardware when explicitly requested on the reference workstation.</summary>
   [HardwareTheory]
   [InlineData(1280, 720, 0.18f)]
   [InlineData(3840, 2160, 0.91f)]
   [InlineData(5120, 2160, 0.54f)]
   [Trait("Category", "Hardware")]
   public void CaptureHardware(int width, int height, float arc)
   {
      string folder = Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR")
         ?? throw new InvalidOperationException("Set UNDA22_CAPTURE_DIR for the hardware test.");
      var frame = new SceneFrame(width, height, 281, arc, 0.7f, 0.6f, 0.82f, 0.4f, arc);
      byte[] bgra = BlueHour.Capture(frame, DriverType.Hardware);
      Assert.Equal(width * height * 4, bgra.Length);
      // Preserve the actual pixels for review when a composition check fails.
      using(var stream = new FileStream(Path.Combine(folder, FormattableString.Invariant($"blue-hour-{width}x{height}.bgra")), FileMode.CreateNew, FileAccess.Write))
      {
         stream.Write(bgra);
      }
      if(width == 1280)
      {
         CheckComposition(bgra);
      }
      Assert.Contains(bgra.Where((_, index) => index % 4 == 2), channel => channel > 220);
   }



   /// <summary>Repeat the 720p hardware composition on a host with no dedicated adapter.</summary>
   [Fact]
   public void PreservesEclipseAndReflection()
   {
      var frame = new SceneFrame(1280, 720, 281, 0.18f, 0.7f, 0.6f, 0.82f, 0.4f, 0.18f);
      CheckComposition(BlueHour.Capture(frame));
   }



   /// <summary>Compare 16 RGB means against the reviewed capture. Allow four code values per channel.</summary>
   private static void CheckComposition(byte[] bgra)
   {
      ReadOnlySpan<byte> reference =
      [
         7, 8, 17, 48, 33, 50, 92, 49, 46, 25, 12, 16,
         7, 7, 15, 38, 28, 44, 60, 33, 27, 20, 10, 15,
         7, 8, 14, 64, 42, 51, 81, 53, 60, 10, 9, 15,
         8, 10, 22, 32, 24, 37, 53, 32, 41, 9, 10, 21,
      ];
      Span<int> sums = stackalloc int[48];
      sums.Clear();
      for(int y = 0; y < 720; ++y)
      {
         for(int x = 0; x < 1280; ++x)
         {
            int pixel = ((y * 1280) + x) * 4;
            int block = (((y / 180) * 4) + (x / 320)) * 3;
            sums[block] += bgra[pixel + 2];
            sums[block + 1] += bgra[pixel + 1];
            sums[block + 2] += bgra[pixel];
         }
      }
      for(int i = 0; i < sums.Length; ++i)
      {
         Assert.InRange(Math.Abs((sums[i] / 57600.0) - reference[i]), 0, 4);
      }
   }



   /// <summary>Publish without a renderer and discard idle frames before creating an expensive device.</summary>
   [Fact]
   public void NoDrawsBeforeVisibility()
   {
      var feed = new SceneFeed();
      Assert.Equal(0UL, feed.Latest().Position);
      feed.Publish(new PlaybackInfo { Position = 1234, State = PlaybackState.Paused });
      Assert.Equal(1234UL, feed.Latest().Position);
      feed.Publish(new PlaybackInfo { Position = 6500, Active = 1, State = PlaybackState.Playing, SourceRate = 48000 });
      Assert.InRange(feed.Latest().Position, 6500UL, 8420UL);
      using var source = new CancellationTokenSource();
      source.Cancel();
      Assert.Throws<OperationCanceledException>(() => BlueHour.Run(feed, 800, 600, false, _ => Assert.Fail("Bound a hidden surface"), source.Token));
      Assert.Equal(0, feed.Draws);
   }



   /// <summary>Drop covered or stale frames. A failed presentation cannot advance the observed clock.</summary>
   [Fact]
   public void RecoversFromHiddenAndFailedPresents()
   {
      var feed = new SceneFeed();
      var pass = new ScenePass(feed, 512, 288, reduced: false);
      feed.Publish(new PlaybackInfo { Position = 48000 });
      feed.Covered = true;
      pass.TryPresent(_ => Assert.Fail("Covered screen drew"));
      feed.Publish(new PlaybackInfo { Position = 96000 });
      feed.Covered = false;
      Assert.Throws<InvalidOperationException>(() => pass.TryPresent(_ => throw new InvalidOperationException("Device lost")));
      Assert.Equal(0, feed.Draws);
      pass.TryPresent(frame => Assert.Equal(2, frame.Seconds));
      pass.TryPresent(_ => Assert.Fail("Paused frame drew twice"));
      Assert.Equal(1, feed.Draws);
      var restarted = new ScenePass(feed, 512, 288, reduced: true);
      restarted.TryPresent(frame => Assert.Equal(0, frame.Seconds));
      Assert.Equal(2, feed.Draws);
   }



   /// <summary>A later endpoint observation can trail an interpolated frame by part of one packet.</summary>
   [Fact]
   public void NeverRewindsOnAnOlderSnapshot()
   {
      var feed = new SceneFeed();
      var pass = new ScenePass(feed, 512, 288, reduced: false);
      feed.Publish(new PlaybackInfo { Position = 96000 });
      pass.TryPresent(frame => Assert.Equal(2, frame.Seconds));
      feed.Publish(new PlaybackInfo { Position = 95800 });
      pass.TryPresent(_ => Assert.Fail("Replayed an older packet"));
      feed.Publish(new PlaybackInfo { Position = 144000 });
      pass.TryPresent(frame => Assert.Equal(3, frame.Seconds));
      Assert.Equal(2, feed.Draws);
   }



   /// <summary>Require a visible musical response in the opening, beyond single-code-value color noise.</summary>
   [Theory]
   [InlineData("bass", 3500)]
   [InlineData("pluck", 1400)]
   [InlineData("lead", 1400)]
   public void RespondsToANoteAtTheSameTime(string voice, int minimum)
   {
      var silent = new SceneFrame(640, 360, 16.025f, 0.2f, 0, 0, 0, 0.4f, 0.2f);
      SceneFrame sounding = voice switch
      {
         "bass" => silent with { Bass = 0.85f },
         "pluck" => silent with { Pluck = 0.92f },
         _ => silent with { Lead = 0.96f },
      };
      byte[] first = BlueHour.Capture(silent);
      byte[] second = BlueHour.Capture(sounding);
      int visible = 0;
      for(int i = 0; i < first.Length; i += 4)
      {
         int delta = Math.Abs(first[i] - second[i]) + Math.Abs(first[i + 1] - second[i + 1]) + Math.Abs(first[i + 2] - second[i + 2]);
         if(delta >= 45)
         {
            ++visible;
         }
      }
      Assert.True(visible >= minimum, $"{voice} changed only {visible} pixels by at least 45 RGB levels.");
   }



   /// <summary>Inspect the sky, illuminated arc and water on a real offscreen target.</summary>
   [Theory]
   [InlineData(512, 288)]
   [InlineData(512, 216)]
   [InlineData(288, 512)]
   public void RendersThePerformance(int width, int height)
   {
      var state = new SceneMotion();
      var snapshot = new PlaybackInfo { Position = 48000 * 16, MusicalEvent = 0x933c4524 };
      SceneFrame frame = state.Sample(snapshot, width, height, false);
      byte[] bgra = BlueHour.Capture(frame);
      Assert.Equal(width * height * 4, bgra.Length);
      Assert.Contains(bgra.Where((_, index) => index % 4 == 2), channel => channel > 200);
      Assert.All(bgra.Where((_, index) => index % 4 == 3), channel => Assert.Equal(255, channel));
      Assert.Contains(Enumerable.Range(width * height * 3 / 4, width * height / 4), index => bgra[(index * 4) + 2] > 50);
      Assert.NotEqual(bgra, BlueHour.Capture(frame with { Arc = 1, Seconds = 44 }));
   }
}
