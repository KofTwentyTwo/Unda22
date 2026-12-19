/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core.Tests;

/// <summary>Verify local playback diagnostics without capturing audio.</summary>
public sealed class PlaybackActivityTests
{
   /// <summary>Collect messages in memory for assertions.</summary>
   private sealed class Journal : IActivityLog
   {
      /// <summary>Keep diagnostic messages in emission order.</summary>
      public List<string> Entries { get; } = [];



      /// <summary>Supply the journal directory expected by the logging interface.</summary>
      public string LogDirectory => "";



      /// <summary>Expose the active test log location.</summary>
      public string CurrentLogFilePath => "";



      /// <summary>Retain informational events in observation order.</summary>
      public void Info(string message) => Entries.Add(message);



      /// <summary>Preserve warnings for comparison with normal transitions.</summary>
      public void Warning(string message) => Entries.Add("warning " + message);



      /// <summary>Record failure messages without a real log sink.</summary>
      public void Error(string message, Exception? exception = null) => Entries.Add("error " + message);
   }



   /// <summary>Keep launch preferences separate from a live performance.</summary>
   [Fact]
   public void FirstLaunchShowsBlueHourAndRestoresOnlyTheVisualStyle()
   {
      System.Text.Json.Serialization.Metadata.JsonTypeInfo<PlayerSettings> settings = PlayerJsonContext.Default.PlayerSettings;
      Assert.Equal(PlayerScene.BlueHour, new PlayerSettings().Visual);
      Assert.Equal(PlayerScene.BlueHour, System.Text.Json.JsonSerializer.Deserialize("{}", settings)!.Visual);
      foreach(PlayerScene? style in new PlayerScene?[] { null, PlayerScene.BlueHour, PlayerScene.Spectrum, PlayerScene.StereoVu })
      {
         var original = new PlayerSettings { Visual = style, ShowSplashScreen = false };
         string json = System.Text.Json.JsonSerializer.Serialize(original, settings);
         PlayerSettings restored = System.Text.Json.JsonSerializer.Deserialize(json, settings)!;
         restored.Sanitize();
         Assert.Equal(style, restored.Visual);
         Assert.False(restored.ShowSplashScreen);
      }
      var invalid = new PlayerSettings { Visual = (PlayerScene)20 };
      invalid.Sanitize();
      Assert.Equal(PlayerScene.BlueHour, invalid.Visual);
   }



   /// <summary>Verify the session identity before the first audible frame.</summary>
   [Fact]
   public void OpeningTheRealPlayerDescribesItsSessionInSilence()
   {
      var log = new Journal();
      using var model = new PlayerViewModel(98765, 20, 96000, log);
      Assert.Equal(0u, model.Snapshot.Active);
      Assert.Contains(log.Entries, line => line.Contains("seed 98765", StringComparison.Ordinal));
      Assert.DoesNotContain(log.Entries, line => line.Contains("Opened shared", StringComparison.Ordinal));
   }



   /// <summary>Use actual source time when reporting the queue.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void ReportsStreamLifetimeAndRealQueueTime(uint rate)
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      activity.DescribeSession(123456UL);
      var playing = new PlaybackInfo { SourceRate = rate, MixRate = 96000, MixChannels = 2, MixBits = 32, State = PlaybackState.Playing, Active = 1, Position = rate, BufferedFrames = rate / 2 };
      activity.Observe(playing, 20, 100);
      int start = log.Entries.Count;
      activity.Observe(playing with { BufferedFrames = rate }, 20, 500);
      Assert.Equal(start, log.Entries.Count);
      activity.Observe(playing with { BufferedFrames = rate * 2, Position = rate * 31 }, 20, 30100);
      activity.Observe(playing with { Active = 0, State = PlaybackState.Paused }, 20, 30200);
      activity.Observe(playing, 20, 30300);
      activity.Observe(playing with { Active = 0, State = PlaybackState.Lost }, 20, 30400);
      string report = string.Join(Environment.NewLine, log.Entries);
      foreach(string text in new[] { "Blue Hour", "Flow", "120 BPM", "F♯ minor", "123456", "Stream 1", "Stream 2",
         "500 ms", "2000 ms", "30 ms requested", "closed", "Phrase 2", "Next", "underruns" })
      {
         Assert.Contains(text, report, StringComparison.Ordinal);
      }
   }



   /// <summary>A Move at six seconds starts a new phrase clock through the return to flow.</summary>
   [Fact]
   public void LogsTurnsFromTheSubmittedMove()
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var frame = new PlaybackInfo { SourceRate = 48000, Position = 288001, PhraseOrigin = 288000, Answering = 1 };
      activity.Observe(frame, 20, 0);
      Assert.Contains(log.Entries, entry => entry.Contains("New bass and melody", StringComparison.Ordinal));
      int count = log.Entries.Count;
      activity.Observe(frame with { Position = 672000 }, 20, 8000);
      Assert.Equal(count, log.Entries.Count);
      activity.Observe(frame with { Position = 672001 }, 20, 8001);
      Assert.Equal(count + 1, log.Entries.Count);
      activity.Observe(frame with { Position = 1056001, Answering = 0 }, 20, 16000);
      Assert.Contains("Phrase 2", log.Entries[^1], StringComparison.Ordinal);
   }



   /// <summary>The hold echoes bar one, so the next complete passage starts at ten seconds, not eight.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void FollowsTheHeldScoreAcrossTheEcho(uint rate)
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var echo = new PlaybackInfo { SourceRate = rate, Position = 2 * rate + 1, Held = 1, State = PlaybackState.Playing };
      activity.Observe(echo, 20, 2000);
      int count = log.Entries.Count;
      PlaybackInfo held = echo with { Position = 10 * rate + 1, CurrentMusic = 0x20159a57, UpcomingMusic = 0x20157a23 };
      activity.Observe(echo with { Position = 10 * rate }, 20, 9999);
      activity.Observe(held, 20, 10000);
      Assert.Contains("Holding · F♯ to E", log.Entries[^1], StringComparison.Ordinal);
      Assert.Contains("Pluck on A · F♯ · E", log.Entries[^1], StringComparison.Ordinal);
      Assert.Equal(count + 1, log.Entries.Count);
      PlaybackInfo last = held with { Position = 18 * rate };
      activity.Observe(last, 20, 17999);
      Assert.Equal(count + 1, log.Entries.Count);
      PlaybackInfo repeat = last with { Position = last.Position + 1, CurrentMusic = held.UpcomingMusic, UpcomingMusic = 0x20195a57 };
      activity.Observe(repeat, 20, 18000);
      Assert.Contains("Pluck on A · E · G♯", log.Entries[^1], StringComparison.Ordinal);
      Assert.Equal(count + 2, log.Entries.Count);
      activity.Observe(repeat with { State = PlaybackState.Paused }, 20, 18001);
      activity.Observe(repeat with { State = PlaybackState.Paused }, 20, 25000);
      Assert.Equal(3, log.Entries.Count(line => line.StartsWith("Score ·", StringComparison.Ordinal)));
   }



   /// <summary>The consumer can still own the old stream when the power notification arrives.</summary>
   [Fact]
   public void InterruptionIsInformationalAndClosesTheStreamOnce()
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var playing = new PlaybackInfo { State = PlaybackState.Playing, Active = 1, SourceRate = 96000, Position = 96000 };
      activity.Observe(playing, 20, 0);
      PlaybackInfo interrupted = playing with { State = PlaybackState.Lost };
      activity.Observe(interrupted, 20, 10);
      activity.Observe(interrupted with { Active = 0 }, 20, 20);
      activity.Observe(interrupted with { Active = 0 }, 20, 30);
      Assert.Single(log.Entries, line => line.Contains("interrupted at frame 96000", StringComparison.Ordinal));
      Assert.Single(log.Entries, line => line.Contains("Stream 1 · Output closed", StringComparison.Ordinal));
      Assert.DoesNotContain(log.Entries, line => line.StartsWith("error", StringComparison.Ordinal) || line.Contains("0x", StringComparison.Ordinal));
      activity.Observe(playing with { Active = 0 }, 20, 40);
      Assert.DoesNotContain(log.Entries, line => line.Contains("recovered", StringComparison.Ordinal));
      activity.Observe(playing, 20, 50);
      activity.Observe(playing with { Position = 97000 }, 20, 60);
      Assert.Single(log.Entries, line => line.Contains("recovered", StringComparison.Ordinal));
   }



   /// <summary>Preserve the exact HRESULT and a useful next step even if shutdown spans two polls.</summary>
   [Theory]
   [InlineData(0x88890004u, "changed or became unavailable")]
   [InlineData(0x88890008u, "audio format")]
   [InlineData(0x8889000Au, "Another app")]
   [InlineData(0x88890010u, "Windows Audio service")]
   [InlineData(0x80070490u, "default output")]
   [InlineData(0x80004005u, "Check your audio output")]
   public void DeviceFailureIsActionableAndReportedOnce(uint code, string guidance)
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var lost = new PlaybackInfo { State = PlaybackState.Lost, Active = 1, SourceRate = 48000, Position = 1234, DeviceError = unchecked((int)code) };
      activity.Observe(lost, 20, 0);
      activity.Observe(lost with { Active = 0 }, 20, 10);
      activity.Observe(lost with { Active = 0 }, 20, 20);
      string failure = Assert.Single(log.Entries, line => line.StartsWith("error", StringComparison.Ordinal));
      Assert.Contains($"0x{code:X8}", failure, StringComparison.Ordinal);
      Assert.Contains("frame 1234", failure, StringComparison.Ordinal);
      Assert.Contains(guidance, failure, StringComparison.Ordinal);
      Assert.Contains("Press Play", failure, StringComparison.Ordinal);
   }



   /// <summary>Read a real native interruption without opening or changing the Windows output.</summary>
   [Fact]
   public void NativeInterruptWithoutDeviceFailureDoesNotPolluteErrorsOnly()
   {
      var log = new Journal();
      var player = NativePlayer.Open(1234);
      using var model = new PlayerViewModel(() => player, 0, log);
      player.Interrupt();
      model.Refresh();
      model.MediaRequest(playing: true);
      Assert.Equal(PlaybackState.Lost, model.Snapshot.State);
      Assert.Equal(0, model.Snapshot.DeviceError);
      Assert.True(model.NeedsOutputCheck);
      Assert.Single(log.Entries, line => line.Contains(PlayerViewModel.OutputAdvice, StringComparison.Ordinal));
      Assert.DoesNotContain(log.Entries, line => line.StartsWith("error", StringComparison.Ordinal));
   }



   /// <summary>Even a failed retry that finishes between polls deserves its own diagnostic.</summary>
   [Fact]
   public void ChangedFailureAndImmediateRetryAreSeparateReports()
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var lost = new PlaybackInfo { State = PlaybackState.Lost, SourceRate = 48000 };
      PlaybackInfo fault = lost with { DeviceError = -1 };
      activity.Observe(lost, 20, 0);
      activity.Observe(fault, 20, 10);
      activity.Observe(fault, 20, 20);
      Assert.Single(log.Entries, line => line.StartsWith("error", StringComparison.Ordinal));
      activity.Observe(fault, 20, 30, playRequested: true);
      activity.Observe(fault, 20, 40);
      Assert.Equal(2, log.Entries.Count(line => line.StartsWith("error", StringComparison.Ordinal)));
      Assert.DoesNotContain(log.Entries, line => line.Contains("recovered", StringComparison.Ordinal));
   }



   /// <summary>A quick retry can observe Active on the old stream until the next audio packet.</summary>
   [Fact]
   public void RetiringStreamDoesNotProveRecovery()
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var playing = new PlaybackInfo { State = PlaybackState.Playing, Active = 1, SourceRate = 48000, Position = 48000 };
      activity.Observe(playing, 20, 0);
      activity.Observe(playing with { State = PlaybackState.Lost, DeviceError = -1 }, 20, 10);
      activity.Observe(playing, 20, 20);
      activity.Observe(playing, 20, 30);
      Assert.DoesNotContain(log.Entries, line => line.Contains("recovered", StringComparison.Ordinal));
      activity.Observe(playing with { Position = 49000 }, 20, 40);
      activity.Observe(playing with { Position = 50000 }, 20, 50);
      Assert.Single(log.Entries, line => line.Contains("recovered", StringComparison.Ordinal));
   }



   /// <summary>Suppress duplicate messages between meaningful changes.</summary>
   [Fact]
   public void ReportsChangesWithoutWritingEveryRefresh()
   {
      var log = new Journal();
      var activity = new PlaybackActivity(log);
      var state = new PlaybackInfo { Position = 1, SourceRate = 96000, State = PlaybackState.Playing, Active = 1, MixRate = 44100, MixChannels = 2, MixBits = 32 };
      activity.Observe(state, 12, 0);
      int count = log.Entries.Count;
      for(int i = 1; i <= 200; ++i)
      {
         activity.Observe(state with { Position = (ulong)i * 2000 }, i % 100, 25 * i);
      }
      Assert.Equal(count, log.Entries.Count);
      activity.Observe(state, 0, 5400);
      Assert.Contains("Muted", log.Entries[^1], StringComparison.Ordinal);
      activity.Observe(state with { Position = 1536001, Pending = PhraseRequest.Hold }, 23, 5500);
      activity.Observe(state with { Position = 1536001, Held = 1, LateRenders = 1, Underruns = 2 }, 23, 5900);
      activity.Observe(state with { State = PlaybackState.Lost, Active = 0, DeviceError = -1 }, 23, 6100);
      activity.Observe(state with { Active = 0 }, 23, 6500);
      activity.Observe(state with { MixRate = 96000 }, 23, 6700);
      string entries = string.Join(Environment.NewLine, log.Entries);
      foreach(string expected in new[] { "44100 Hz", "96000 Hz", "Phrase 2", "Hold", "23%", "warning", "error", "FFFFFFFF", "recovered" })
      {
         Assert.Contains(expected, entries, StringComparison.Ordinal);
      }
   }
}
