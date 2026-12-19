/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Unda22.Core;
using Xunit.Abstractions;


namespace Unda22.Graphics.Tests;

/// <summary>Measure the production player and composition swap chain without moving, covering or activating any desktop window.</summary>
public sealed class WorkdayTests(ITestOutputHelper output)
{
   /// <summary>Compare the audio clock with elapsed wall time.</summary>
   private readonly Stopwatch _clock = new();



   /// <summary>Track queue behavior across load changes.</summary>
   private BufferSample _buffer = new(0);



   /// <summary>Timestamp of the previous progress observation.</summary>
   private double _lastTime;



   /// <summary>Source frame at the start of measurement.</summary>
   private ulong _first;



   /// <summary>Previous submitted frame used to detect stalls.</summary>
   private ulong _last;



   /// <summary>Keep the endpoint format distinct from synthesis.</summary>
   private uint _mix;



   /// <summary>Convert source frame deltas to elapsed seconds.</summary>
   private uint _sourceHz;



   /// <summary>Use the same first minute for the regular hardware suite and the explicit eight-hour run.</summary>
   [HardwareTheory]
   [InlineData(22UL)]
   [Trait("Category", "Hardware")]
   public async Task PlaysThroughSceneChanges(ulong seed)
   {
      string directory = Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") ?? throw new InvalidOperationException("No capture directory.");
      int seconds = Environment.GetEnvironmentVariable("UNDA22_WORKDAY_SECONDS") switch
      {
         null or "" or "60" => 60,
         "120" => 120,
         "28800" => 28800,
         _ => throw new InvalidOperationException("Select a 60, 120 or 28800 second run."),
      };
      _sourceHz = Environment.GetEnvironmentVariable("UNDA22_WORKDAY_SOURCE_HZ") switch
      {
         null or "" or "96000" => 96000,
         "48000" => 48000,
         _ => throw new InvalidOperationException("Select a 48000 or 96000 Hz source."),
      };
      string path = Path.Combine(directory, "workday.csv");
      using(var log = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true })
      using(var player = new PlayerViewModel(seed, 0, _sourceHz))
      {
         log.WriteLine("elapsed,frames,mixHz,underruns,late,held,pending,phase,width,height,target,draws,observed,sourceHz,changes,fallbackSeconds,minBufferedFrames,polls,maxGapMs");
         await StartAsync(player);
         for(int start = 0; start < seconds; start += 30)
         {
            bool hold = start % 60 == 0;
            System.Windows.Input.ICommand command = hold ? player.StayCommand : player.MoveCommand;
            Assert.True(command.CanExecute(null));
            command.Execute(null);
            _buffer.Observe(_clock.Elapsed.TotalSeconds, player.Snapshot.BufferedFrames);
            Assert.Equal(hold ? PhraseRequest.Hold : PhraseRequest.Move, player.Snapshot.Pending);

            // Exercise full-screen and scaled player buffers on the same continuous audio clock.
            if(start % 600 < 120)
            {
               await ExerciseSurfaceAsync(player, log, start);
            }
            else
            {
               for(int offset = 5; offset <= 25; offset += 5)
               {
                  await ObserveAsync(player, log, start + offset, "off");
               }
            }
            Assert.Equal(PhraseRequest.None, player.Snapshot.Pending);
            Assert.Equal(hold, player.Snapshot.Held != 0);
            await ObserveAsync(player, log, start + 30, "off");
         }
      }
      output.WriteLine($"Workday {seconds} {Digest(path)}");
      foreach(string file in new[] { "Unda22.Graphics.Tests.dll", "Unda22.Graphics.dll", "Unda22.Core.dll", "unda22_engine.dll", "unda22_player.dll" })
      {
         output.WriteLine($"{file} {Digest(Path.Combine(AppContext.BaseDirectory, file))}");
      }
   }



   /// <summary>Compare sampled output without retaining full frames.</summary>
   private static string Digest(string path)
   {
      using FileStream stream = File.OpenRead(path);
      return Convert.ToHexString(SHA256.HashData(stream));
   }



   /// <summary>Wait for the session to start before collecting observations.</summary>
   private async Task StartAsync(PlayerViewModel player)
   {
      Assert.True(player.ToggleCommand.CanExecute(null));
      player.Play();
      for(int i = 0; i < 100 && player.Snapshot.Active == 0; ++i)
      {
         await Task.Delay(50);
         player.Refresh();
      }
      Assert.NotEqual(0u, player.Snapshot.Active);
      _mix = player.Snapshot.MixRate;
      Assert.NotEqual(0u, _mix);
      _first = _last = player.Snapshot.Position;
      _clock.Start();
   }



   /// <summary>Present into a composition swap chain. The desktop suite separately covers binding to a real WinUI panel.</summary>
   private async Task ExerciseSurfaceAsync(PlayerViewModel player, StreamWriter log, int start)
   {
      (int panelWidth, int panelHeight, double scale) = (start % 600) switch
      {
         0 => (1920, 1080, 2.0),
         30 => (4096, 1728, 1.25),
         60 => (648, 280, 1.25),
         90 => (341, 901, 1.5),
         _ => throw new InvalidOperationException("Unexpected surface interval."),
      };
      int width = (int)Math.Round(panelWidth * scale);
      int height = (int)Math.Round(panelHeight * scale);
      var feed = new SceneFeed();
      feed.FitPanel(panelWidth, panelHeight);
      feed.Publish(player.Snapshot);
      using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      var worker = Task.Run(() => BlueHour.Run(feed, width, height, false, surface => Assert.NotEqual(0, surface), stop.Token), stop.Token);
      try
      {
         await ObserveAsync(player, log, start + 5, "starting", feed, width, height);
         await ObserveAsync(player, log, start + 10, "spectrum", feed, width, height);
         await ObserveAsync(player, log, start + 15, "vu", feed, width, height);
         feed.Covered = true;
         await ObserveAsync(player, log, start + 20, "covered", feed, width, height);
         feed.Covered = false;
         await ObserveAsync(player, log, start + 25, "resumed", feed, width, height);
      }
      finally
      {
         await stop.CancelAsync();
         await worker.WaitAsync(TimeSpan.FromSeconds(3));
      }
   }



   /// <summary>Track actual changes in the pre-gain analysis published to one running swap chain.</summary>
   private sealed class Observation(string phase, uint rate)
   {
      /// <summary>Analyze bands only in the spectrum phase.</summary>
      private readonly SpectrumMeter? _spectrum = phase is "spectrum" ? new SpectrumMeter(rate, false) : null;



      /// <summary>Simulate needle response only in the VU phase.</summary>
      private readonly StereoVu? _vu = phase is "vu" ? new StereoVu(rate, false) : null;



      /// <summary>Retain band levels for the next presentation.</summary>
      private SpectrumLevels _levels;



      /// <summary>Carry the two channel readings between frames.</summary>
      private Vector2 _needles;



      /// <summary>Count transitions exercised under load.</summary>
      public int Changes { get; private set; }



      /// <summary>Send the current audio state to the scene.</summary>
      public void Publish(PlayerViewModel player, SceneFeed feed)
      {
         PlaybackInfo info = player.Snapshot;
         if(_spectrum is not null && player.ReadSamples(_spectrum.Samples))
         {
            SpectrumLevels levels = _spectrum.Analyze(info.Position);
            if(levels != default && levels != _levels)
            {
               ++Changes;
            }
            _levels = levels;
         }
         else if(_vu is not null && player.ReadSamples(_vu.Samples))
         {
            Vector2 needles = _vu.Analyze(info.Position);
            if(needles.X > 0 && needles.Y > 0 && needles != _needles)
            {
               ++Changes;
            }
            _needles = needles;
         }
         feed.Publish(info, _spectrum is null ? null : _levels, _vu is null ? null : _needles);
      }
   }



   /// <summary>Include settling, command refreshes and time without a swap chain in the audio measurement.</summary>
   private sealed class BufferSample(double start)
   {
      /// <summary>Carry the timestamp across intervals so a slow handoff remains visible.</summary>
      public double LastPoll { get; private set; } = start;



      /// <summary>Bound what may have gone unnoticed between snapshots.</summary>
      public double MaxGapMs { get; private set; }



      /// <summary>Keep the smallest reading even if the queue refills before the interval ends.</summary>
      public uint MinBufferedFrames { get; private set; } = uint.MaxValue;



      /// <summary>Count only fresh reads of the player state.</summary>
      public int Polls { get; private set; }



      /// <summary>Record the source frame count without another call into the player.</summary>
      public void Observe(double now, uint frames)
      {
         MaxGapMs = Math.Max(MaxGapMs, (now - LastPoll) * 1000);
         LastPoll = now;
         MinBufferedFrames = Math.Min(MinBufferedFrames, frames);
         ++Polls;
      }
   }



   /// <summary>Keep a transient low reading and the time between windows even after the queue recovers.</summary>
   [Fact]
   public void CapturesReserveAcrossRefreshes()
   {
      var window = new BufferSample(5.0);
      window.Observe(5.25, 192000);
      window.Observe(5.375, 960);
      window.Observe(5.5, 192000);
      Assert.Equal(960u, window.MinBufferedFrames);
      Assert.Equal(3, window.Polls);
      Assert.Equal(250, window.MaxGapMs);

      var next = new BufferSample(window.LastPoll);
      next.Observe(5.625, 192000);
      Assert.Equal(192000u, next.MinBufferedFrames);
      Assert.Equal(1, next.Polls);
      Assert.Equal(125, next.MaxGapMs);
   }



   /// <summary>Reproduce a late render followed by a healthy recovery partway through a spectrum sample.</summary>
   [Fact]
   public void RecoveryDuringMeasurement()
   {
      var budget = new SceneBudget(false);
      var draw = TimeSpan.FromMilliseconds(2);
      budget.Observe(draw, 2);
      budget.Observe(draw, 3);
      for(int frame = 0; frame < 41; ++frame)
      {
         budget.Observe(draw, 3);
      }
      Assert.Equal(30, budget.Rate);

      var sample = new FrameSample(0, budget.Rate);
      double elapsed = 0;
      int draws = 0;
      while(elapsed + 1.0 / budget.Rate < 4.5033)
      {
         elapsed += 1.0 / budget.Rate;
         ++draws;
         budget.Observe(draw, 3);
         sample.Observe(elapsed, budget.Rate);
      }
      sample.Observe(4.5033, budget.Rate);
      Assert.Equal(191, draws);
      Assert.Equal(60, budget.Rate);
      Assert.InRange(sample.Fallback, 2.63, 2.64);
      Assert.True(sample.WithinBudget(draws, 4.5033));
      Assert.False(sample.WithinBudget(draws - 25, 4.5033));
      Assert.False(new FrameSample(0, 60).WithinBudget(draws, 4.5033));
   }



   /// <summary>Integrate the target sampled at each refresh independently of actual frame submissions.</summary>
   private sealed class FrameSample(double start, int initialRate)
   {
      /// <summary>Start of the current rate interval.</summary>
      private double _last = start;



      /// <summary>Frame budget during this interval.</summary>
      private int _rate = initialRate;



      /// <summary>Accumulate time spent at the lower presentation rate.</summary>
      internal double Fallback { get; private set; }



      /// <summary>Sample resource and playback counters together.</summary>
      internal void Observe(double now, int rate)
      {
         if(_rate == 30)
         {
            Fallback += now - _last;
         }
         _last = now;
         _rate = rate;
      }



      /// <summary>Compare the measured window with the resource limits.</summary>
      internal bool WithinBudget(long draws, double observed)
      {
         double expected = 30 * Fallback + 60 * (observed - Fallback);
         return Math.Abs(draws - expected) <= expected * 0.10;
      }
   }



   /// <summary>Allow 500 ms for an in-flight frame to settle. Sample active chains at the player's 25 ms cadence.</summary>
   private async Task ObserveAsync(PlayerViewModel player, StreamWriter log, int second, string phase, SceneFeed? feed = null, int width = 0, int height = 0)
   {
      var observation = new Observation(phase, _sourceHz);
      await PublishUntilAsync(player, feed, observation, second - 4.5);
      int baseline = observation.Changes;
      double before = _clock.Elapsed.TotalSeconds;
      long previous = BlueHour.Presentations;
      long submitted = feed?.Draws ?? 0;
      FrameSample? sample = phase is "spectrum" or "vu" or "resumed" ? new FrameSample(before, feed!.TargetRate) : null;
      await PublishUntilAsync(player, feed, observation, second, sample);
      int changes = observation.Changes - baseline;
      double elapsed = _buffer.LastPoll;
      double finished = _clock.Elapsed.TotalSeconds;
      double observed = finished - before;
      long draws = BlueHour.Presentations - previous;
      int rate = feed?.TargetRate ?? 0;
      sample?.Observe(finished, rate);
      PlaybackInfo info = player.Snapshot;
      log.WriteLine(string.Create(CultureInfo.InvariantCulture,
         $"{elapsed:F4},{info.Position},{info.MixRate},{info.Underruns},{info.LateRenders},{info.Held},{(uint)info.Pending},"
         + $"{phase},{width},{height},{rate},{draws},{observed:F4},{info.SourceRate},{changes},{sample?.Fallback ?? 0:F4},"
         + $"{_buffer.MinBufferedFrames},{_buffer.Polls},{_buffer.MaxGapMs:F3}"));
      if(phase is "spectrum" or "vu")
      {
         Assert.True(changes >= 2, $"No sustained {phase} activity at {second} seconds.");
         Assert.True(feed!.Draws > submitted);
      }
      Assert.InRange(elapsed, second, second + 0.25);
      Assert.InRange(observed, 4.25, 4.75);
      Assert.InRange((info.Position - _last) / (double)_sourceHz - (elapsed - _lastTime), -0.25, 0.25);
      Assert.True(Math.Abs((info.Position - _first) / (double)_sourceHz - elapsed) < 0.25 + elapsed * 0.0005);
      _buffer = new BufferSample(elapsed);
      _lastTime = elapsed;
      _last = info.Position;
      if(phase is "off" or "covered")
      {
         Assert.Equal(0, draws);
      }
      else if(phase is "starting")
      {
         Assert.True(draws > 0);
      }
      else
      {
         Assert.True(rate is 30 or 60);
         Assert.True(sample!.WithinBudget(draws, observed),
            $"{phase} at {second}s presented {draws} frames over {observed:F4}s with {sample.Fallback:F4}s at 30 FPS.");
      }
   }



   /// <summary>Keep scene updates running until the requested observation boundary.</summary>
   private async Task PublishUntilAsync(PlayerViewModel player, SceneFeed? feed, Observation observation, double end, FrameSample? sample = null)
   {
      while(_buffer.LastPoll < end)
      {
         double delay = Math.Clamp((end - _clock.Elapsed.TotalSeconds) * 1000, 1, feed is null ? 200 : 25);
         await Task.Delay((int)delay);
         player.Refresh();
         PlaybackInfo info = player.Snapshot;
         _buffer.Observe(_clock.Elapsed.TotalSeconds, info.BufferedFrames);
         Assert.Equal(PlaybackState.Playing, info.State);
         Assert.NotEqual(0u, info.Active);
         Assert.Equal(0, info.DeviceError);
         Assert.Equal(_mix, info.MixRate);
         Assert.Equal(_sourceHz, info.SourceRate);
         Assert.Equal(0UL, info.Underruns);
         if(feed is not null)
         {
            sample?.Observe(_clock.Elapsed.TotalSeconds, feed.TargetRate);
            observation.Publish(player, feed);
         }
      }
   }
}
