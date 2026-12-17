/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;


namespace Unda22.Core.Tests;

/// <summary>Keep directions tied to the heard music and the chosen controls.</summary>
public sealed class ListeningNotesTests
{
   /// <summary>Describe the submitted signal, including the boundaries between intensity bands.</summary>
   [Theory]
   [InlineData(0, "opening")]
   [InlineData(38, "Space")]
   [InlineData(104, "groove")]
   [InlineData(160, "melody")]
   [InlineData(242, "crest")]
   public void NamesTheActualEnergy(int level, string phrase)
   {
      var info = new PlaybackInfo { MusicalEvent = (uint)level << 24, Position = 96000 };
      var notes = ListeningNotes.From(info);
      Assert.Contains(phrase, notes.Now, StringComparison.OrdinalIgnoreCase);
      Assert.Contains("7 bars", notes.Next, StringComparison.Ordinal);
      Assert.Equal(notes, ListeningNotes.From(info with { State = PlaybackState.Playing }));
   }



   /// <summary>Only a pending request or held state can promise a particular next action.</summary>
   [Theory]
   [InlineData(PhraseRequest.None, 0, "1 bar")]
   [InlineData(PhraseRequest.None, 1, "variations")]
   [InlineData(PhraseRequest.Hold, 0, "Hold")]
   [InlineData(PhraseRequest.Flow, 1, "flow")]
   [InlineData(PhraseRequest.Move, 1, "answer")]
   public void DescribesNextPhrase(PhraseRequest pending, int held, string expected)
   {
      var info = new PlaybackInfo { Position = 767999, Pending = pending, Held = (uint)held };
      var notes = ListeningNotes.From(info);
      Assert.Contains(expected, notes.Next, StringComparison.OrdinalIgnoreCase);
      if(held == 1)
      {
         Assert.Contains("holding", notes.Now, StringComparison.OrdinalIgnoreCase);
      }
      Assert.Contains("8 bars", ListeningNotes.From(new PlaybackInfo { Position = 768000 }).Next, StringComparison.Ordinal);
   }



   /// <summary>A mid-phrase Move begins a full eight-bar response on the submitted bar.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void FollowsTheNewDownbeat(uint rate)
   {
      var info = new PlaybackInfo { SourceRate = rate, Position = rate * 6 + 1, PhraseOrigin = 6 * rate, Answering = 1 };
      var notes = ListeningNotes.From(info);
      Assert.Equal("New bass and melody", notes.Now);
      Assert.StartsWith("8 bars", notes.Next, StringComparison.Ordinal);
      Assert.StartsWith("1 bar ", ListeningNotes.From(info with { Position = rate * 21 }).Next, StringComparison.Ordinal);
      Assert.Equal(notes, ListeningNotes.From(info with { State = PlaybackState.Paused }));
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



   /// <summary>After the shared opening, the two native sessions crest at different times despite identical clocks.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void UsesSubmittedMusicAcrossLaterArcs(uint sourceRate)
   {
      var atTurn = new PlaybackInfo { SourceRate = sourceRate, State = PlaybackState.Playing, Position = 1328UL * sourceRate + sourceRate / 40 };
      var first = ListeningNotes.From(atTurn with { MusicalEvent = 0x82494023 });
      var second = ListeningNotes.From(atTurn with { MusicalEvent = 0xd4453d23 });
      Assert.Equal("A steady, rolling groove", first.Now);
      Assert.Equal("Near the crest of the build", second.Now);
      Assert.Equal("8 bars to the next phrase", first.Next);
      Assert.Equal(first.Next, second.Next);
      PlaybackInfo later = atTurn with { Position = atTurn.Position + 128UL * sourceRate, MusicalEvent = 0xd14c4226 };
      var crest = ListeningNotes.From(later);
      Assert.Equal(second.Now, crest.Now);
      Assert.Equal(first.Now, ListeningNotes.From(later with { MusicalEvent = 0x6d453d23 }).Now);
      Assert.Equal(crest, ListeningNotes.From(later with { State = PlaybackState.Paused }));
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
