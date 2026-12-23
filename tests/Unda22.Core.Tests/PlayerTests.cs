/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json;


namespace Unda22.Core.Tests;

/// <summary>Exercise the UI contract without starting a window or an audible endpoint.</summary>
public sealed class PlayerTests
{
   /// <summary>Suspend can arrive while the UI thread is still displaying Playing.</summary>
   [Fact]
   public async Task SuspendStopsTheOutputBeforeTheUiCatchesUp()
   {
      var audio = new MemoryPlayer { Connected = true, Held = true };
      using var model = new PlayerViewModel(() => audio, 35);
      model.Play();
      int notifications = 0;
      model.PropertyChanged += (_, _) => notifications++;
      await Task.Run(model.SuspendOutput);
      Assert.Equal(PlaybackState.Lost, audio.Read().State);
      Assert.Equal(0, notifications);
      Assert.Equal(PlaybackState.Playing, model.Snapshot.State);
      model.MediaRequest(playing: true);
      Assert.Equal(PlaybackState.Lost, model.Snapshot.State);
      Assert.Contains("Check your audio output", model.Status, StringComparison.Ordinal);
      Assert.Equal(PlayerViewModel.OutputAdvice, model.QualityHelp);
      Assert.True(model.HasEngine);
      Assert.True(model.ToggleCommand.CanExecute(null));
      Assert.True(model.ToggleMuteCommand.CanExecute(null));
      Assert.Equal(35, model.Volume);
      Assert.Equal("Release", model.HoldLabel);
      model.ToggleCommand.Execute(null);
      Assert.Equal(PlaybackState.Playing, model.Snapshot.State);
      model.Dispose();
      await Task.Run(model.SuspendOutput);
      Assert.Equal(1, audio.Interruptions);
   }



   /// <summary>A queued hardware key must not clear route loss during the UI polling interval.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public void MediaCommandCannotClearAnUnobservedFault(bool play)
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 17);
      model.Play();
      audio.Interrupt();
      Assert.True(model.IsPlaying);
      model.MediaRequest(play);
      Assert.Equal(PlaybackState.Lost, audio.Read().State);
      Assert.False(model.MediaKeysEnabled);
      Assert.False(model.IsPlaying);
      Assert.Equal("Play", model.ActionText);
   }



   /// <summary>A replaced endpoint cannot be accepted by a hardware media key during an ordinary pause.</summary>
   [Fact]
   public void ChangedOutputRequiresDeliberatePlayAfterPause()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 34);
      model.Play();
      model.StayCommand.Execute(null);
      model.Pause();
      audio.RouteChanged = true;
      model.MediaRequest(playing: true);
      Assert.Equal(PlaybackState.Lost, model.Snapshot.State);
      Assert.Contains("Check your audio output", model.Status, StringComparison.Ordinal);
      Assert.Equal("Cancel hold", model.HoldLabel);
      Assert.Equal(34, model.Volume);
      model.MediaRequest(playing: true);
      Assert.False(model.IsPlaying);
      model.ToggleCommand.Execute(null);
      Assert.True(model.IsPlaying);
      Assert.Equal("Cancel hold", model.HoldLabel);
      Assert.Equal(0.34f, audio.Gain);
   }



   /// <summary>Media keys can control a deliberate session but cannot start one at launch or wake.</summary>
   [Fact]
   public void OnlyTheListenerCanStartOrRearmTheMediaSession()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 10);
      model.SuspendOutput();
      model.MediaRequest(playing: true);
      Assert.Equal("Ready", model.Status);
      Assert.False(model.MediaKeysEnabled);
      audio.Connected = true;
      Assert.False(model.IsPlaying);
      model.Play();
      model.MediaRequest(playing: false);
      Assert.False(model.IsPlaying);
      model.MediaRequest(playing: true);
      Assert.True(model.IsPlaying);
      model.Pause();
      Assert.Equal("Paused", model.Status);
      Assert.Equal("Paused", model.StatusLabel);
      Assert.True(model.ShowQuality);
      Assert.True(model.MediaKeysEnabled);
      model.SuspendOutput();
      Assert.True(model.MediaKeysEnabled);
      model.Refresh();
      Assert.False(model.MediaKeysEnabled);
      Assert.Equal("Paused", model.StatusLabel);
      Assert.True(model.NeedsOutputCheck);
      Assert.False(model.ShowQuality);
      Assert.Contains("Check your audio output", model.Status, StringComparison.Ordinal);
      model.MediaRequest(playing: true);
      Assert.False(model.IsPlaying);
      Assert.Equal(0, audio.Interruptions);
      model.Play();
      Assert.True(model.IsPlaying);
      Assert.True(model.MediaKeysEnabled);
      Assert.Equal("Playing", model.Status);
      Assert.Equal("Playing", model.StatusLabel);
      Assert.True(model.ShowQuality);
   }



   /// <summary>Silent startup. Pause never resets the session. A lost device requires deliberate Play.</summary>
   [Fact]
   public void TransportRetainsPositionAndGain()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 20);
      Assert.Equal("Play", model.ActionText);
      Assert.Equal(0.2f, audio.Gain);
      model.ToggleCommand.Execute(null);
      Assert.Equal("Pause", model.ActionText);
      Assert.Equal("\uE769", model.ActionGlyph);
      Assert.Equal("Starting", model.Status);
      audio.Connected = true;
      model.Refresh();
      Assert.Equal("Playing", model.Status);
      model.Pause();
      Assert.Equal("Paused", model.Status);
      model.Play();
      model.Volume = 0;
      Assert.Equal(0, audio.Gain);
      Assert.True(model.IsPlaying);
      model.ToggleCommand.Execute(null);
      Assert.False(model.IsPlaying);
      model.Play();
      model.SuspendOutput();
      model.Refresh();
      Assert.Contains("output", model.Status, StringComparison.Ordinal);
      Assert.False(model.IsPlaying);
      model.Refresh();
      Assert.Equal(1, audio.Interruptions);
      model.Play();
      Assert.True(model.IsPlaying);
      model.Pause();
      model.SuspendOutput();
      model.Refresh();
      Assert.Equal(1, audio.Interruptions);
      model.Dispose();
      Assert.True(audio.IsDisposed);
      model.Play();
      model.Refresh();
   }



   /// <summary>Announce new formats once per change, even when the transport stays in Playing.</summary>
   [Fact]
   public void OutputHelpFollowsTheCurrentMix()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 20);
      Assert.Contains("48 kHz", model.QualityHelp, StringComparison.Ordinal);
      Assert.Contains("when the audio output opens", model.QualityHelp, StringComparison.Ordinal);
      model.Play();
      var changes = new List<string>();
      model.PropertyChanged += (_, args) =>
      {
         if(args.PropertyName is nameof(PlayerViewModel.QualityHelp))
         {
            changes.Add(model.QualityHelp);
         }
      };
      audio.Connected = true;
      model.Refresh();
      Assert.Equal("Playing", model.Status);
      Assert.Equal("Source 48 kHz float  ·  Windows\u00A0mix 44.1\u00A0kHz", model.Quality);
      Assert.Equal("Windows resamples the 48 kHz source to 44.1 kHz for this output.", Assert.Single(changes));
      audio.Rate = 96000;
      model.Refresh();
      model.Refresh();
      Assert.Equal("Source 48 kHz float  ·  Windows\u00A0mix 96\u00A0kHz", model.Quality);
      Assert.Equal(2, changes.Count);
      Assert.Contains("48 kHz source to 96 kHz", changes[1], StringComparison.Ordinal);
      Assert.Contains("adds no detail", changes[1], StringComparison.Ordinal);
      audio.Connected = false;
      audio.Interrupt();
      model.Refresh();
      Assert.Equal(3, changes.Count);
      Assert.Equal(PlayerViewModel.OutputAdvice, changes[2]);
      audio.Connected = true;
      model.Play();
      Assert.Equal(4, changes.Count);
      Assert.Equal(changes[1], changes[3]);
      audio.Rate = audio.SourceRate;
      model.Refresh();
      Assert.Contains("matches the 48 kHz source", model.QualityHelp, StringComparison.Ordinal);
   }



   /// <summary>Use the current Windows failure in the player and guide without accepting a new route.</summary>
   [Theory]
   [InlineData(0x88890004u, "Output lost", "selected device")]
   [InlineData(0x88890008u, "format", "Windows Sound settings")]
   [InlineData(0x8889000Au, "Output busy", "Another app")]
   [InlineData(0x88890010u, "Windows Audio", "Windows Audio service")]
   [InlineData(0x80070490u, "default output", "default output")]
   [InlineData(0x80004005u, "Check your audio output", "Check your audio output")]
   public void ExplainsOutputFailureBeforeRetry(uint error, string action, string detail)
   {
      var audio = new MemoryPlayer { Position = 96000, Held = true };
      using var model = new PlayerViewModel(() => audio, 7);
      model.Play();
      audio.DeviceError = unchecked((int)error);
      audio.Interrupt();
      model.Refresh();
      model.MediaRequest(playing: true);
      Assert.Equal(PlaybackState.Lost, model.Snapshot.State);
      Assert.False(model.MediaKeysEnabled);
      Assert.Equal("Paused", model.StatusLabel);
      Assert.Contains(action, model.Status, StringComparison.Ordinal);
      Assert.Contains("Play", model.Status, StringComparison.Ordinal);
      Assert.Contains(detail, model.QualityHelp, StringComparison.Ordinal);
      Assert.DoesNotContain("0x", model.Status, StringComparison.Ordinal);
      Assert.Equal(96000UL, model.Snapshot.Position);
      Assert.Equal(1u, model.Snapshot.Held);
      Assert.Equal(0.07f, audio.Gain);
   }



   /// <summary>A different failure can arrive without an intervening Playing or format change.</summary>
   [Fact]
   public void RefreshesAdviceOnlyWhenTheFailureChanges()
   {
      var audio = new MemoryPlayer { DeviceError = unchecked((int)0x8889000A) };
      using var model = new PlayerViewModel(() => audio, 11);
      model.Play();
      audio.Interrupt();
      model.Refresh();
      var changes = new List<string>();
      model.PropertyChanged += (_, args) =>
      {
         if(args.PropertyName is nameof(PlayerViewModel.QualityHelp))
         {
            changes.Add(model.QualityHelp);
         }
      };
      model.Refresh();
      Assert.Empty(changes);
      audio.DeviceError = unchecked((int)0x80070490);
      model.Refresh();
      model.Refresh();
      Assert.Contains("default output", Assert.Single(changes), StringComparison.Ordinal);
      Assert.Contains("default output", model.Status, StringComparison.Ordinal);
      audio.DeviceError = 0;
      audio.Connected = true;
      model.Play();
      Assert.Equal("Playing", model.Status);
      Assert.Empty(model.OutputPrompt);
      Assert.True(model.MediaKeysEnabled);
      Assert.Equal(2, changes.Count);
      Assert.Contains("44.1 kHz", changes[1], StringComparison.Ordinal);
   }



   /// <summary>Restore the same linear gain after toggling mute while playing.</summary>
   [Fact]
   public void MuteKeepsTheGroove()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 0);
      model.Play();
      model.Volume = 42;
      Assert.Equal("42%", model.VolumeLabel);
      Assert.Equal("Mute", model.MuteLabel);
      Assert.Equal("\uE767", model.VolumeGlyph);
      model.ToggleMuteCommand.Execute(null);
      Assert.Equal("Unmute", model.MuteLabel);
      Assert.Equal("\uE74F", model.VolumeGlyph);
      Assert.Equal(0, audio.Gain);
      model.ToggleMuteCommand.Execute(null);
      Assert.Equal(0.42f, audio.Gain);
      Assert.True(model.IsPlaying);
   }



   /// <summary>Slider or keyboard silence must never restore the default or a previous louder mute.</summary>
   [Theory]
   [InlineData(4, 4)]
   [InlineData(81, 3)]
   [InlineData(28, 1)]
   public void UnmuteRestoresMostRecentNonzeroVolume(int initial, int latest)
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, initial);
      if(initial != latest)
      {
         model.ToggleMuteCommand.Execute(null);
         model.Volume = latest;
      }
      model.Volume = 0;
      Assert.Equal(0, audio.Gain);
      model.ToggleMuteCommand.Execute(null);
      Assert.Equal(latest, model.Volume);
      Assert.Equal(latest / 100f, audio.Gain);
      Assert.False(model.IsPlaying);
   }



   /// <summary>Load old profiles, remembered mute levels and stale values without starting the transport.</summary>
   [Theory]
   [InlineData("""{"Volume":0}""", 20)]
   [InlineData("""{"Volume":0,"LastAudibleVolume":7}""", 7)]
   [InlineData("""{"Volume":0,"LastAudibleVolume":100}""", 100)]
   [InlineData("""{"Volume":5,"LastAudibleVolume":99}""", 5)]
   public void MutedProfileRestoresOnlyOnUnmute(string json, double expected)
   {
      PlayerSettings settings = JsonSerializer.Deserialize(json, PlayerJsonContext.Default.PlayerSettings)!;
      settings.Sanitize();
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, settings.Volume, lastAudibleVolume: settings.LastAudibleVolume);
      Assert.Equal((float)(settings.Volume / 100), audio.Gain);
      if(model.Volume > 0)
      {
         model.ToggleMuteCommand.Execute(null);
      }
      Assert.Equal(0, audio.Gain);
      Assert.Equal(expected, model.LastAudibleVolume);
      model.ToggleMuteCommand.Execute(null);
      Assert.Equal((float)(expected / 100), audio.Gain);
      Assert.False(model.IsPlaying);
   }



   /// <summary>Invalid restore levels fall back without lifting mute or reaching the native gain setter.</summary>
   [Theory]
   [InlineData(double.NaN)]
   [InlineData(double.PositiveInfinity)]
   [InlineData(-1)]
   [InlineData(0)]
   [InlineData(101)]
   public void RejectsInvalidUnmuteLevels(double level)
   {
      var settings = new PlayerSettings { Volume = 0, LastAudibleVolume = level };
      settings.Sanitize();
      Assert.Equal(0, settings.Volume);
      Assert.Equal(20, settings.LastAudibleVolume);
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 0, lastAudibleVolume: level);
      Assert.Equal(0, audio.Gain);
      model.ToggleMuteCommand.Execute(null);
      Assert.Equal(0.2f, audio.Gain);
   }



   /// <summary>Missing, incompatible and unavailable installations present an actionable message.</summary>
   [Theory]
   [InlineData(0)]
   [InlineData(1)]
   [InlineData(2)]
   [InlineData(3)]
   [InlineData(4)]
   public void FailedStartup(int failure)
   {
      using var model = new PlayerViewModel(() => throw failure switch
      {
         0 => new DllNotFoundException(),
         1 => new EntryPointNotFoundException(),
         2 => new NotSupportedException(),
         3 => new BadImageFormatException(),
         _ => new InvalidOperationException(),
      }, 30);
      Assert.False(model.ToggleCommand.CanExecute(null));
      Assert.False(model.ToggleMuteCommand.CanExecute(null));
      Assert.False(model.StayCommand.CanExecute(null));
      Assert.False(model.MoveCommand.CanExecute(null));
      Assert.False(model.IsPlaying);
      Assert.Equal("Audio engine unavailable", model.Quality);
      Assert.Equal(model.Status, model.QualityHelp);
      Assert.Contains(failure == 4 ? "Close and reopen Unda22" : "Reinstall Unda22", model.Status, StringComparison.Ordinal);
      model.Refresh();
      model.Play();
      model.Pause();
      model.SuspendOutput();
      model.Refresh();
   }



   /// <summary>Use the real DLL and force an ABI mismatch. Never submit audible data.</summary>
   [Fact]
   public void RealHandleRejectsStaleAbi()
   {
      Assert.Throws<NotSupportedException>(() => NativePlayer.Open(22, 0));
      Assert.Throws<NotSupportedException>(() => NativePlayer.Open(22, 6));
      Assert.Throws<NotSupportedException>(() => NativePlayer.Open(22, 7));
      using var output = NativePlayer.Open(22);
      output.SetVolume(0);
      Assert.Equal(48000u, output.Read().SourceRate);
      output.Request(PhraseRequest.Hold);
      output.Request(PhraseRequest.ModeDeepFocus);
      Assert.Equal(PhraseRequest.Hold, output.Read().Pending);
      Assert.Equal(PhraseRequest.ModeFlow, output.Read().Mode);
      Assert.Equal(PhraseRequest.ModeDeepFocus, output.Read().PendingMode);
      output.Request(PhraseRequest.ModeLessMelody);
      Assert.Equal(PhraseRequest.ModeLessMelody, output.Read().PendingMode);
      output.Request(PhraseRequest.ModeFlow);
      Assert.Equal(PhraseRequest.None, output.Read().PendingMode);
      Assert.Equal(PhraseRequest.Hold, output.Read().Pending);
      output.SetPlaying(true);
      output.Interrupt();
      output.Resume();
      Assert.Equal(PlaybackState.Lost, output.Read().State);
      output.SetPlaying(false);
      Assert.Throws<InvalidOperationException>(() => output.SetVolume(-1));
      output.Dispose();
      Assert.Throws<ObjectDisposedException>(() => output.Read());
   }



   /// <summary>Read the real ABI through the production constructor, including the paused controls.</summary>
   [Fact]
   public void StartsQuietly()
   {
      using var model = new PlayerViewModel(22, double.NaN);
      Assert.Equal(20, model.Volume);
      Assert.True(model.ToggleMuteCommand.CanExecute(null));
      Assert.Equal("Ready", model.Status);
      Assert.Equal("Play", model.ActionText);
      Assert.Equal("\uE768", model.ActionGlyph);
      PlaybackInfo fresh = model.Snapshot;
      Assert.Equal(0u, fresh.Active);
      Assert.Equal(0u, fresh.MixChannels);
      Assert.Equal(0u, fresh.MixBits);
      Assert.Equal(0, fresh.DeviceError);
      Assert.Equal(0UL, fresh.Underruns);
      Assert.Equal(0UL, fresh.LateRenders);
      Assert.Equal(0u, fresh.BufferedFrames);
      Assert.Equal(0u, fresh.MusicalEvent);
      Assert.Equal(96, System.Runtime.InteropServices.Marshal.SizeOf<PlaybackInfo>());
   }



   /// <summary>All mode menus reflect the queued choice until playback catches up.</summary>
   [Fact]
   public void ModePickersFollowPendingSelection()
   {
      var audio = new MemoryPlayer { Mode = PhraseRequest.ModeLessMelody };
      using var model = new PlayerViewModel(() => audio, 10);
      Assert.Equal(PhraseRequest.ModeLessMelody, model.SelectedMode);
      model.SetMode(PhraseRequest.ModeDeepFocus);
      Assert.Equal(PhraseRequest.ModeDeepFocus, model.SelectedMode);
   }



   /// <summary>Mode requests stay pending until the producer confirms submission.</summary>
   [Fact]
   public void FocusFollowsSubmittedAudio()
   {
      var audio = new MemoryPlayer { Held = true };
      using var model = new PlayerViewModel(() => audio, 10);
      Assert.Equal("FLOW", model.ModeLabel);
      model.SetMode(PhraseRequest.ModeDeepFocus);
      Assert.Equal("FLOW → DEEP FOCUS", model.ModeLabel);
      model.SetMode(PhraseRequest.ModeFlow);
      Assert.Equal("FLOW", model.ModeLabel);
      model.SetMode(PhraseRequest.ModeDeepFocus);
      model.SetMode(PhraseRequest.ModeLessMelody);
      Assert.Equal("FLOW → LESS MELODY", model.ModeLabel);
      Assert.Throws<ArgumentOutOfRangeException>(() => model.SetMode(PhraseRequest.Move));
      model.StayCommand.Execute(null);
      Assert.Equal(PhraseRequest.Flow, audio.Pending);
      Assert.Equal("FLOW → LESS MELODY", model.ModeLabel);
      audio.Held = false;
      audio.Pending = PhraseRequest.None;
      audio.Mode = PhraseRequest.ModeLessMelody;
      audio.PendingMode = PhraseRequest.None;
      model.Refresh();
      Assert.Equal("LESS MELODY", model.ModeLabel);
      model.CompactMode = true;
      Assert.Equal("LESS MELODY", model.DisplayedMode);
      model.SetMode(PhraseRequest.ModeDeepFocus);
      Assert.Equal("LESS → DEEP", model.DisplayedMode);
      Assert.Equal("LESS MELODY → DEEP FOCUS", model.ModeLabel);
      model.CompactMode = false;
      Assert.Equal(model.ModeLabel, model.DisplayedMode);
      audio.Mode = PhraseRequest.ModeDeepFocus;
      audio.PendingMode = PhraseRequest.None;
      model.Refresh();
      Assert.Equal("DEEP FOCUS", model.ModeLabel);
      model.SetMode(PhraseRequest.ModeFlow);
      Assert.Equal("DEEP FOCUS → FLOW", model.ModeLabel);
      audio.Mode = PhraseRequest.ModeFlow;
      audio.PendingMode = PhraseRequest.None;
      model.Refresh();
      Assert.Equal("FLOW", model.ModeLabel);
      Assert.Equal("Stay here", model.HoldLabel);
      Assert.Equal(PhraseRequest.None, audio.Pending);
   }



   /// <summary>Show queued, held and moving states without consuming changes while paused.</summary>
   [Fact]
   public void DirectionCommandsUseAudibleFeedback()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 10);
      Assert.Equal("Stay here", model.HoldLabel);
      model.StayCommand.Execute(null);
      Assert.Equal(PhraseRequest.Hold, audio.Pending);
      Assert.Equal("Cancel hold", model.HoldLabel);
      Assert.Contains("Cancel", model.HoldHelp, StringComparison.Ordinal);
      model.StayCommand.Execute(null);
      Assert.Equal(PhraseRequest.Flow, audio.Pending);
      Assert.Equal("Keep the set moving", model.Notes.Next);
      Assert.Contains("buffer", model.Notes.Detail, StringComparison.Ordinal);
      audio.Pending = PhraseRequest.None;
      audio.Held = true;
      model.Refresh();
      Assert.Equal("Release", model.HoldLabel);
      Assert.Contains("Play", model.HoldHelp, StringComparison.Ordinal);
      model.StayCommand.Execute(null);
      Assert.Equal("Keep holding", model.HoldLabel);
      Assert.Contains("release", model.HoldHelp, StringComparison.Ordinal);
      model.StayCommand.Execute(null);
      Assert.Equal(PhraseRequest.Hold, audio.Pending);
      Assert.Equal("Stay with this groove", model.Notes.Next);
      Assert.DoesNotContain("echo", model.Notes.Detail, StringComparison.Ordinal);
      model.MoveCommand.Execute(null);
      model.Pause();
      Assert.False(model.MoveCommand.CanExecute(null));
      Assert.False(model.StayCommand.CanExecute(null));
      Assert.Equal("Move queued", model.MoveLabel);
      Assert.Equal(model.MoveHelp, model.HoldHelp);
      Assert.Contains("Play", model.MoveHelp, StringComparison.Ordinal);
      model.Play();
      Assert.Equal(PhraseRequest.Move, model.Snapshot.Pending);
      Assert.Contains("queued", model.MoveHelp, StringComparison.Ordinal);
      Assert.DoesNotContain("Play", model.MoveHelp, StringComparison.Ordinal);
      audio.Held = false;
      audio.Pending = PhraseRequest.None;
      model.Refresh();
      Assert.Equal("Move on", model.MoveLabel);
      Assert.True(model.StayCommand.CanExecute(null));
   }



   /// <summary>Only estimate the wait when the endpoint is playing. Keep a request through an interruption.</summary>
   [Fact]
   public void DirectionHelpFollowsPlayback()
   {
      var audio = new MemoryPlayer();
      using var model = new PlayerViewModel(() => audio, 10);
      Assert.Contains("Play", model.HoldHelp, StringComparison.Ordinal);
      Assert.Contains("Play", model.MoveHelp, StringComparison.Ordinal);
      model.Play();
      Assert.DoesNotContain("seconds", model.MoveHelp, StringComparison.Ordinal);
      audio.Connected = true;
      model.Refresh();
      Assert.Contains("two to four seconds", model.MoveHelp, StringComparison.Ordinal);
      Assert.Contains("echo", model.HoldHelp, StringComparison.Ordinal);
      audio.Held = true;
      model.Refresh();
      Assert.Contains("build", model.HoldHelp, StringComparison.Ordinal);
      model.MoveCommand.Execute(null);
      model.SuspendOutput();
      model.Refresh();
      Assert.True(model.NeedsOutputCheck);
      Assert.Equal("Move queued", model.MoveLabel);
      Assert.Equal(model.HoldHelp, model.MoveHelp);
      Assert.Contains("Play", model.MoveHelp, StringComparison.Ordinal);
      Assert.DoesNotContain("seconds", model.MoveHelp, StringComparison.Ordinal);
   }



   /// <summary>Follow submitted frames through a pause, a route change and a day boundary without polling the wall clock.</summary>
   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void ElapsedTimeUsesSourceFrames(uint rate)
   {
      var audio = new MemoryPlayer { Connected = true, SourceRate = rate, Position = 0 };
      using var model = new PlayerViewModel(() => audio, 20);
      Assert.Equal("0:00:00", model.Elapsed);
      int updates = 0;
      model.PropertyChanged += (_, args) =>
      {
         if(args.PropertyName is nameof(PlayerViewModel.Elapsed))
         {
            ++updates;
         }
      };
      model.Play();
      audio.Position = rate - 1;
      model.Refresh();
      Assert.Equal(0, updates);
      audio.Position = 3599UL * rate;
      model.Refresh();
      Assert.Equal("0:59:59", model.Elapsed);
      model.ToggleCommand.Execute(null);
      audio.Connected = false;
      model.Refresh();
      Assert.Equal("0:59:59", model.Elapsed);
      Assert.Equal(1, updates);
      audio.Connected = true;
      audio.Rate = 96000;
      model.Play();
      audio.Position = 3600UL * rate;
      model.Refresh();
      Assert.Equal("1:00:00", model.Elapsed);
      audio.Held = true;
      audio.Position = 90061UL * rate;
      model.Refresh();
      Assert.Equal("25:01:01", model.Elapsed);
      Assert.Equal("Elapsed listening time 25:01:01", model.ElapsedName);
      Assert.Equal(3, updates);
      audio.Interrupt();
      model.Refresh();
      Assert.Equal("25:01:01", model.Elapsed);
   }



   /// <summary>A simulated destination lets controls observe failure with no OS settings change.</summary>
   private sealed class MemoryPlayer : IPlayer
   {
      /// <summary>Simulate the transport without opening an endpoint.</summary>
      private PlaybackState _state;



      /// <summary>Keep the last requested phrase direction.</summary>
      internal PhraseRequest Pending { get; set; }



      /// <summary>Represent a hold acknowledged by the producer.</summary>
      internal bool Held { get; set; }



      /// <summary>Mode of the most recent submitted sample.</summary>
      internal PhraseRequest Mode { get; set; } = PhraseRequest.ModeFlow;



      /// <summary>Selection awaiting its first submitted downbeat.</summary>
      internal PhraseRequest PendingMode { get; set; }



      /// <summary>Simulate a confirmed Windows format.</summary>
      internal bool Connected { get; set; }



      /// <summary>Simulate an output change while the endpoint is closed.</summary>
      internal bool RouteChanged { get; set; }



      /// <summary>Resume only the previously accepted destination.</summary>
      public void Resume() => _state = RouteChanged ? PlaybackState.Lost : PlaybackState.Playing;



      /// <summary>Last requested gain.</summary>
      internal float Gain { get; private set; }



      /// <summary>Track ownership in the test.</summary>
      internal bool IsDisposed { get; private set; }



      /// <summary>Count explicit suspends.</summary>
      internal int Interruptions { get; private set; }



      /// <inheritdoc/>
      public void SetVolume(float gain) => Gain = gain;



      /// <inheritdoc/>
      public void SetPlaying(bool playing) => _state = playing ? PlaybackState.Playing : PlaybackState.Paused;



      /// <summary>Test mixer rates independently of synthesis.</summary>
      internal uint Rate { get; set; } = 44100;



      /// <summary>Keep the source clock independent of Windows mix changes.</summary>
      internal uint SourceRate { get; init; } = 48000;



      /// <summary>Allow the clock tests to advance submitted frames without sleeping.</summary>
      internal ulong? Position { get; set; }



      /// <summary>Latest HRESULT from the simulated output.</summary>
      internal int DeviceError { get; set; }



      /// <inheritdoc/>
      public PlaybackInfo Read() => new()
      {
         State = _state,
         Pending = Pending,
         Mode = Mode,
         PendingMode = PendingMode,
         Held = Held ? 1u : 0,
         SourceRate = SourceRate,
         Active = Connected ? 1u : 0,
         MixRate = Connected ? Rate : 0,
         Position = Position ?? (Connected ? 120u : 0),
         DeviceError = DeviceError,
      };



      /// <inheritdoc/>
      public void Request(PhraseRequest direction)
      {
         if(direction is PhraseRequest.ModeFlow or PhraseRequest.ModeDeepFocus or PhraseRequest.ModeLessMelody)
         {
            PendingMode = direction == Mode ? PhraseRequest.None : direction;
         }
         else
         {
            Pending = direction;
         }
      }



      /// <inheritdoc/>
      public void Interrupt()
      {
         ++Interruptions;
         _state = PlaybackState.Lost;
      }



      /// <inheritdoc/>
      public void Dispose() => IsDisposed = true;
   }
}
