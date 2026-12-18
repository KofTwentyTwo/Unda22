/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;


namespace Unda22.Core.Tests;

/// <summary>Keep directions tied to the heard music and the chosen controls.</summary>
public sealed class ListeningNotesTests
{
   /// <summary>Seed 22 at eight seconds per passage. The first lead enters two minutes into the score.</summary>
   [Fact]
   public void FollowsTheScoreAtConstantEnergy()
   {
      var opening = new PlaybackInfo { Position = 1, CurrentMusic = 0x00175a23, UpcomingMusic = 0x00195a57 };
      PlaybackInfo later = opening with { Position = 112 * 48000 + 1, CurrentMusic = 0x01152a5c, UpcomingMusic = 0x01552a23 };
      var start = ListeningNotes.From(opening);
      Assert.Equal("Follow the opening pluck", start.Now);
      Assert.Contains("F♯", start.Next, StringComparison.Ordinal);
      Assert.Contains("A · E · F♯", start.Detail, StringComparison.Ordinal);
      Assert.Contains("D to C♯", start.Detail, StringComparison.Ordinal);
      Assert.Equal("I’ll bring in the lead on A", ListeningNotes.From(later).Next);
      Assert.Contains("A · C♯ · E", ListeningNotes.From(later).Detail, StringComparison.Ordinal);
      Assert.False(ListeningNotes.Changed(opening, opening with { Position = 384000, MusicalEvent = uint.MaxValue }));
      Assert.True(ListeningNotes.Changed(opening, opening with { Position = 384001 }));
      Assert.True(ListeningNotes.Changed(opening, later));
      Assert.Equal(start, ListeningNotes.From(opening with { Position = 384000, State = PlaybackState.Paused }));
   }



   /// <summary>A requested change cancels the old preview, including its detailed guide.</summary>
   [Theory]
   [InlineData(PhraseRequest.Hold, 0, "echo")]
   [InlineData(PhraseRequest.Flow, 1, "build")]
   [InlineData(PhraseRequest.Move, 1, "bass")]
   public void PrioritizesDirections(PhraseRequest pending, int held, string expected)
   {
      var info = new PlaybackInfo { Position = 767999, Pending = pending, Held = (uint)held, CurrentMusic = 0x00175a23, UpcomingMusic = 0x00195a57 };
      var notes = ListeningNotes.From(info);
      Assert.Contains(expected, notes.Next, StringComparison.OrdinalIgnoreCase);
      Assert.DoesNotContain("F♯", notes.Detail, StringComparison.Ordinal);
      Assert.Equal(held == 1, notes.Now.Contains("holding", StringComparison.OrdinalIgnoreCase));
      Assert.True(ListeningNotes.Changed(info, info with { Pending = PhraseRequest.None, Held = 0 }));
   }



   /// <summary>Wait for an intact held passage. Follow its actual notes across a loop or a pause.</summary>
   [Fact]
   public void FollowsTheHeldVariation()
   {
      var echo = new PlaybackInfo { Position = 96001, Held = 1 };
      Assert.Contains("vary", ListeningNotes.From(echo).Next, StringComparison.Ordinal);
      PlaybackInfo held = echo with { Position = 480001, CurrentMusic = 0x20159a57, UpcomingMusic = 0x20157a23 };
      var notes = ListeningNotes.From(held);
      Assert.Equal("Holding · F♯ to E", notes.Now);
      Assert.Equal("Pluck on A · F♯ · E", notes.Next);
      Assert.Contains("A · G♯ · E", notes.Detail, StringComparison.Ordinal);
      Assert.Contains("Release", notes.Detail, StringComparison.Ordinal);
      Assert.Equal(notes, ListeningNotes.From(held with { State = PlaybackState.Paused }));
      PlaybackInfo repeat = held with { Position = 864001, CurrentMusic = held.UpcomingMusic, UpcomingMusic = 0x20195a57 };
      Assert.True(ListeningNotes.Changed(held, repeat));
      Assert.Equal("Holding · D to C♯", ListeningNotes.From(repeat).Now);
      Assert.Equal("Pluck on A · E · G♯", ListeningNotes.From(repeat).Next);
      Assert.Equal("Just the pulse and chords", ListeningNotes.From(repeat with { UpcomingMusic = 0x01000035 }).Next);
      Assert.Contains("Lead on A", ListeningNotes.From(repeat with { UpcomingMusic = 0x01552a23 }).Next, StringComparison.Ordinal);
   }



   /// <summary>A mid-phrase Move starts its own question and answer. Release never restarts the introduction.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void FollowsTheNewDownbeat(uint rate)
   {
      var info = new PlaybackInfo { SourceRate = rate, Position = rate * 6 + 1, PhraseOrigin = 6 * rate, Answering = 1, CurrentMusic = 0x002a723c, UpcomingMusic = 0x01195a57 };
      var notes = ListeningNotes.From(info);
      Assert.Equal("New bass and melody", notes.Now);
      Assert.Equal("One more reply, then space", notes.Next);
      Assert.Equal(notes, ListeningNotes.From(info with { Position = rate * 14, State = PlaybackState.Paused }));
      Assert.Equal("Back to the set over F♯", ListeningNotes.From(info with { Position = rate * 14 + 1 }).Next);
      Assert.DoesNotContain("opening", ListeningNotes.From(info with { Answering = 0 }).Now, StringComparison.Ordinal);
      Assert.True(ListeningNotes.Changed(info, info with { Answering = 0 }));
      Assert.True(ListeningNotes.Changed(info, info with { PhraseOrigin = 0 }));
   }



   /// <summary>Native reference playback doubles the sample clock, preserving musical and visual time.</summary>
   [Fact]
   public void ReferenceClockKeepsTheSamePhrase()
   {
      using var player = new PlayerViewModel(22, 0, 96000);
      Assert.Equal(96000u, player.Snapshot.SourceRate);
      Assert.Contains("96 kHz", player.Quality, StringComparison.Ordinal);
      float[] history = [1, 1, 1, 1];
      Assert.True(player.ReadSamples(history));
      Assert.All(history, sample => Assert.Equal(0, sample));
      Assert.False(player.ReadSamples(history.AsSpan(0, 3)));
      var normal = new PlaybackInfo { Position = 309001, MusicalEvent = 0x12010723, SourceRate = 48000 };
      PlaybackInfo high = normal with { Position = normal.Position * 2, SourceRate = 96000 };
      Assert.Equal(ListeningNotes.From(normal), ListeningNotes.From(high));
      Assert.Equal(new SceneMotion().Sample(normal, 640, 360, false), new SceneMotion().Sample(high, 640, 360, false));
   }



   /// <summary>Exercise the score transitions used by both guide text and compact player wording.</summary>
   [Theory]
   [InlineData(0x00175a23u, 0x08175a23u, "ticks between beats")]
   [InlineData(0x08175a23u, 0x00175a23u, "thin out the drums")]
   [InlineData(0x20175a23u, 0x40175a23u, "lift the groove")]
   [InlineData(0x40175a23u, 0x20175a23u, "ease the groove")]
   [InlineData(0x00152a7cu, 0x01000035u, "without the tune")]
   [InlineData(0x01000035u, 0x002a723cu, "pluck back")]
   [InlineData(0x01552a23u, 0x00195a57u, "pluck take over")]
   [InlineData(0x00e7ac32u, 0x02e7ac32u, "high octave")]
   [InlineData(0x02e7ac32u, 0x00e7ac32u, "high lead")]
   [InlineData(0x01da7975u, 0x05da7935u, "higher pluck")]
   [InlineData(0x05da7935u, 0x01da7975u, "high pluck")]
   [InlineData(0x01552a33u, 0x00e7ac32u, "answers itself")]
   [InlineData(0x00e7ac32u, 0x01552a33u, "one bar of lead")]
   public void NamesUpcomingChange(uint current, uint upcoming, string text)
   {
      var info = new PlaybackInfo { CurrentMusic = current, UpcomingMusic = upcoming };
      var notes = ListeningNotes.From(info);
      Assert.Contains(text, notes.Next, StringComparison.Ordinal);
      Assert.True(ListeningNotes.Changed(info, info with { UpcomingMusic = current }));
      Assert.Equal(notes, ListeningNotes.From(info with { State = PlaybackState.Paused }));
   }



   /// <summary>Repeated music still offers different ways in. A ninth second can change the cue, a new sixteenth cannot.</summary>
   [Fact]
   public void GuidesTheEarThroughRepeatedFigures()
   {
      const uint Rise = 0x00175a23;
      const uint Fall = 0x012a723c;
      uint[] words = [Rise, Fall, 0x01175a23, 0x00175a57, 0x006022c3, 0x066a5523, 0x04505a72, 0x0040223c, 0x00e7ac32, 0x04175a57];
      var crest = new PlaybackInfo { Position = 384001, CurrentMusic = 0xf6e7ac7c, UpcomingMusic = 0xf6da7935 };
      Assert.Contains("crest", ListeningNotes.From(crest).Now, StringComparison.Ordinal);
      Assert.Contains("ticks", ListeningNotes.From(crest with { Position = 4 * 384000 + 1 }).Now, StringComparison.Ordinal);
      foreach(uint current in words)
      {
         var cues = new HashSet<ListeningNotes>();
         for(ulong section = 1; section <= 5; ++section)
         {
            foreach(uint next in words)
            {
               var info = new PlaybackInfo { Position = 1 + section * 384000, CurrentMusic = current, UpcomingMusic = next };
               var cue = ListeningNotes.From(info);
               Assert.DoesNotContain("next phrase", cue.Next, StringComparison.Ordinal);
               Assert.DoesNotContain(" · .", cue.Detail, StringComparison.Ordinal);
               if(next == Rise)
               {
                  cues.Add(cue);
               }
            }
         }
         Assert.True(cues.Count >= 3, $"Insufficient variety over {current:x8}.");
      }
   }



   /// <summary>Map the optional spectrum to the exact six registers following the eclipse parameters.</summary>
   [Fact]
   public void MeterDoesNotOverwriteSceneRegisters()
   {
      var levels = new SpectrumLevels(new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 12),
         new(13, 14, 15, 16), new(17, 18, 19, 20), new(21, 22, 23, 24));
      var motion = new SceneMotion();
      SceneFrame frame = motion.Sample(default, 720, 360, false) with { Meter = System.Numerics.Vector3.UnitX, Bands = levels };
      Assert.Equal(1, frame.Meter.X);
      Assert.Equal(levels, frame.Bands);
      Assert.Equal(1, frame.Bands.Sub.X);
      Assert.Equal(5, frame.Bands.Bass.X);
      Assert.Equal(9, frame.Bands.LowMid.X);
      Assert.Equal(13, frame.Bands.Mid.X);
      Assert.Equal(17, frame.Bands.HighMid.X);
      Assert.Equal(21, frame.Bands.Treble.X);
      ReadOnlySpan<float> data = System.Runtime.InteropServices.MemoryMarshal.Cast<SceneFrame, float>([frame]);
      Assert.Equal(36, data.Length);
      Assert.Equal(frame.Afterglow, data[8]);
      Assert.Equal(1, data[9]);
      for(int i = 0; i < 24; ++i)
      {
         Assert.Equal(i + 1, data[12 + i]);
      }
   }



   /// <summary>Old settings keep a quiet start and repair unsupported preferences.</summary>
   [Fact]
   public void PreservesListeningDefaults()
   {
      var value = new PlayerSettings();
      Assert.True(value.ShowSplashScreen);
      value.ShowSplashScreen = false;
      string json = System.Text.Json.JsonSerializer.Serialize(value, PlayerJsonContext.Default.PlayerSettings);
      PlayerSettings? saved = System.Text.Json.JsonSerializer.Deserialize(json, PlayerJsonContext.Default.PlayerSettings);
      Assert.NotNull(saved);
      saved.Sanitize();
      Assert.False(saved.ShowSplashScreen);
      Assert.True(value.ShowNotes);
      Assert.True(value.ReferenceRate);
      Assert.Equal(AppTheme.Dark, value.ThemeKind);
      value.Theme = "invalid";
      value.Sanitize();
      Assert.Equal(nameof(AppTheme.System), value.Theme);
   }
}
