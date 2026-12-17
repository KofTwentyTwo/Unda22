/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core.Tests;

public sealed class PlaybackActivityTests
{
   private sealed class Journal : IActivityLog
   {
      public List<string> Entries { get; } = [];
      public string LogDirectory => "";
      public string CurrentLogFilePath => "";



      public void Info(string message) => Entries.Add(message);



      public void Warning(string message) => Entries.Add("warning " + message);



      public void Error(string message, Exception? exception = null) => Entries.Add("error " + message);
   }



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
      activity.Observe(state with { Position = 1536000, Pending = PhraseRequest.Hold }, 23, 5500);
      activity.Observe(state with { Position = 1536000, Held = 1, LateRenders = 1, Underruns = 2 }, 23, 5900);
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
