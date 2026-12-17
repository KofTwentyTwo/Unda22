/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Security.Cryptography;
using Unda22.Core;
using Xunit.Abstractions;


namespace Unda22.Graphics.Tests;

/// <summary>Measure the production player and composition swap chain without moving, covering or activating any desktop window.</summary>
public sealed class WorkdayTests(ITestOutputHelper output)
{
   private readonly Stopwatch _clock = new();
   private double _lastTime;
   private ulong _first;
   private ulong _last;
   private uint _mix;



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
         "28800" => 28800,
         _ => throw new InvalidOperationException("Select a 60-second or 28800-second run."),
      };
      string path = Path.Combine(directory, "workday.csv");
      using(var log = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true })
      using(var player = new PlayerViewModel(seed, 0, 96000))
      {
         log.WriteLine("elapsed,frames,mixHz,underruns,late,held,pending,phase,width,height,target,draws,observed");
         await StartAsync(player);
         for(int start = 0; start < seconds; start += 30)
         {
            bool hold = start % 60 == 0;
            System.Windows.Input.ICommand command = hold ? player.StayCommand : player.MoveCommand;
            Assert.True(command.CanExecute(null));
            command.Execute(null);
            Assert.Equal(hold ? PhraseRequest.Hold : PhraseRequest.Move, player.Snapshot.Pending);

            // Every ten minutes, create two fresh surfaces. Keep the rest audio only.
            if(start % 600 < 60)
            {
               await ExerciseSurfaceAsync(player, log, start, hold ? 3840 : 5120);
            }
            else
            {
               for(int offset = 5; offset <= 20; offset += 5)
               {
                  await ObserveAsync(player, log, start + offset, "off");
               }
            }
            await ObserveAsync(player, log, start + 25, "off");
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



   private static string Digest(string path)
   {
      using FileStream stream = File.OpenRead(path);
      return Convert.ToHexString(SHA256.HashData(stream));
   }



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
   private async Task ExerciseSurfaceAsync(PlayerViewModel player, StreamWriter log, int start, int width)
   {
      var feed = new SceneFeed();
      feed.Publish(player.Snapshot);
      using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      var worker = Task.Run(() => BlueHour.Run(feed, width, 2160, false, surface => Assert.NotEqual(0, surface), stop.Token), stop.Token);
      try
      {
         await ObserveAsync(player, log, start + 5, "starting", feed, width);
         await ObserveAsync(player, log, start + 10, "drawing", feed, width);
         feed.Covered = true;
         await ObserveAsync(player, log, start + 15, "covered", feed, width);
         feed.Covered = false;
         await ObserveAsync(player, log, start + 20, "resumed", feed, width);
      }
      finally
      {
         await stop.CancelAsync();
         await worker.WaitAsync(TimeSpan.FromSeconds(3));
      }
   }



   /// <summary>Allow 500 ms for an in-flight frame to settle. Sample active chains at the player's 25 ms cadence.</summary>
   private async Task ObserveAsync(PlayerViewModel player, StreamWriter log, int second, string phase, SceneFeed? feed = null, int width = 0)
   {
      await PublishUntilAsync(player, feed, second - 4.5);
      double before = _clock.Elapsed.TotalSeconds;
      long previous = BlueHour.Presentations;
      await PublishUntilAsync(player, feed, second);
      double elapsed = _clock.Elapsed.TotalSeconds;
      double observed = elapsed - before;
      long draws = BlueHour.Presentations - previous;
      int rate = feed?.TargetRate ?? 0;
      PlaybackInfo info = player.Snapshot;
      log.WriteLine(FormattableString.Invariant($"{elapsed:F4},{info.Position},{info.MixRate},{info.Underruns},{info.LateRenders},{info.Held},{(uint)info.Pending},{phase},{width},{(feed is null ? 0 : 2160)},{rate},{draws},{observed:F4}"));
      Assert.InRange(elapsed, second, second + 0.25);
      Assert.InRange(observed, 4.25, 4.75);
      Assert.InRange((info.Position - _last) / 96000.0 - (elapsed - _lastTime), -0.25, 0.25);
      Assert.True(Math.Abs((info.Position - _first) / 96000.0 - elapsed) < 0.25 + elapsed * 0.0005);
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
         Assert.InRange(draws / observed, rate * 0.90, rate * 1.10);
      }
   }



   private async Task PublishUntilAsync(PlayerViewModel player, SceneFeed? feed, double end)
   {
      while(_clock.Elapsed.TotalSeconds < end)
      {
         double delay = Math.Clamp((end - _clock.Elapsed.TotalSeconds) * 1000, 1, feed is null ? 200 : 25);
         await Task.Delay((int)delay);
         player.Refresh();
         PlaybackInfo info = player.Snapshot;
         Assert.Equal(PlaybackState.Playing, info.State);
         Assert.NotEqual(0u, info.Active);
         Assert.Equal(0, info.DeviceError);
         Assert.Equal(_mix, info.MixRate);
         Assert.Equal(96000u, info.SourceRate);
         Assert.Equal(0UL, info.Underruns);
         feed?.Publish(info);
      }
   }
}
