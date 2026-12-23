/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core;

/// <summary>Keep playback state, recovery messages and gain independent of any window lifetime.</summary>
public sealed partial class PlayerViewModel : ObservableObject, IDisposable
{
   /// <summary>Size the transport for both playback states.</summary>
   public const string PauseText = "Pause";



   /// <summary>The longer response when a release is pending.</summary>
   public const string KeepHoldingText = "Keep holding";



   /// <summary>The pending state can wrap on compact displays.</summary>
   public const string MoveQueuedText = "Move queued";



   /// <summary>Serialize transport changes with disposal.</summary>
   private readonly Lock _transport = new();



   /// <summary>Optional local diagnostics for this player.</summary>
   private readonly PlaybackActivity? _activity;



   /// <summary>Allow media resume only for a previously approved route.</summary>
   private bool _mediaArmed;



   /// <summary>Avoid refreshing the clock within the same second.</summary>
   private ulong _elapsedSeconds;



   /// <summary>Own the playback endpoint until disposal.</summary>
   private IPlayer? _output;



   /// <summary>Create the single in-process Windows player with a fresh musical seed.</summary>
   public PlayerViewModel(ulong seed, double volume, uint sourceRate = 48000, IActivityLog? log = null, double lastAudibleVolume = PlayerSettings.DefaultVolume)
      : this(() => NativePlayer.OpenAtRate(seed, sourceRate), volume, log, lastAudibleVolume)
   {
      _activity?.DescribeSession(seed);
   }



   /// <summary>Apply the saved gain before any possible Play command.</summary>
   internal PlayerViewModel(Func<IPlayer> open, double volume, IActivityLog? log = null, double lastAudibleVolume = PlayerSettings.DefaultVolume)
   {
      ArgumentNullException.ThrowIfNull(open);
      LastAudibleVolume = PlayerSettings.RestoreLevel(lastAudibleVolume);
      Volume = double.IsFinite(volume) ? Math.Clamp(volume, 0, 100) : PlayerSettings.DefaultVolume;
      try
      {
         _output = open();
         _output.SetVolume((float)(Volume / 100));
         _activity = log is null ? null : new PlaybackActivity(log);
         Refresh();
      }
      catch(Exception error) when(error is DllNotFoundException or EntryPointNotFoundException or NotSupportedException or BadImageFormatException or InvalidOperationException)
      {
         Dispose();
         Status = error is InvalidOperationException
            ? "Audio could not start. Close and reopen Unda22."
            : "Audio components are missing or incompatible. Reinstall Unda22 for Windows x64.";
         log?.Error(Status);
      }
   }



   /// <summary>Linear volume percentage. Changes affect the next audio packet.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(VolumeLabel))]
   [NotifyPropertyChangedFor(nameof(VolumeGlyph))]
   [NotifyPropertyChangedFor(nameof(MuteLabel))]
   public partial double Volume { get; set; }



   /// <summary>Keep the last positive level across slider, keyboard and mini player changes.</summary>
   public double LastAudibleVolume { get; private set; }



   /// <summary>Give the slider a persistent numeric readout.</summary>
   public string VolumeLabel => string.Create(CultureInfo.InvariantCulture, $"{Volume:0}%");



   /// <summary>Keep the sound indicator in sync with an explicit zero gain.</summary>
   public string VolumeGlyph => Volume == 0 ? "\uE74F" : "\uE767";



   /// <summary>Expose the next mute action to assistive technology.</summary>
   public string MuteLabel => Volume == 0 ? "Unmute" : "Mute";



   /// <summary>Silence output immediately without pausing or disturbing the master.</summary>
   [RelayCommand(CanExecute = nameof(HasEngine))]
   private void ToggleMute() => Volume = Volume > 0 ? 0 : LastAudibleVolume;



   /// <summary>Keep the audible mode first while the buffer drains.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(DisplayedMode))]
   public partial string ModeLabel { get; private set; } = "FLOW";



   /// <summary>Use short names when the mode shares its row with the tempo.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(DisplayedMode))]
   public partial bool CompactMode { get; set; }



   /// <summary>Keep both choices visible in a narrow column and the full names in the accessible label.</summary>
   public string DisplayedMode => CompactMode ? DescribeMode(true) : ModeLabel;



   /// <summary>Check the requested mode in every picker while the audible mode catches up.</summary>
   public PhraseRequest SelectedMode => Snapshot.PendingMode is PhraseRequest.None ? Snapshot.Mode : Snapshot.PendingMode;



   /// <summary>Abbreviate only a queued pair. A single mode fits in either layout.</summary>
   private string DescribeMode(bool compact)
   {
      bool queued = Snapshot.PendingMode != PhraseRequest.None;
      string current = ModeName(Snapshot.Mode, compact && queued);
      return queued ? $"{current} → {ModeName(Snapshot.PendingMode, compact)}" : current;
   }



   /// <summary>Use the same name on either side of the transition arrow.</summary>
   private static string ModeName(PhraseRequest mode, bool compact) => mode switch
   {
      PhraseRequest.ModeDeepFocus => compact ? "DEEP" : "DEEP FOCUS",
      PhraseRequest.ModeLessMelody => compact ? "LESS" : "LESS MELODY",
      _ => "FLOW",
   };



   /// <summary>Apply the mode separately from Stay here and Move on.</summary>
   public void SetMode(PhraseRequest mode)
   {
      if(mode is not (PhraseRequest.ModeFlow or PhraseRequest.ModeDeepFocus or PhraseRequest.ModeLessMelody))
      {
         throw new ArgumentOutOfRangeException(nameof(mode));
      }
      _output?.Request(mode);
      Refresh();
   }



   /// <summary>Update short written cues only when their meaning changes.</summary>
   [ObservableProperty]
   public partial ListeningNotes Notes { get; private set; } = ListeningNotes.From(default);



   /// <summary>True while preparing or actively playing the performance.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(ActionText))]
   [NotifyPropertyChangedFor(nameof(ActionGlyph))]
   public partial bool IsPlaying { get; private set; }



   /// <summary>Windows may offer media keys only for a session the listener has armed on this route.</summary>
   [ObservableProperty]
   public partial bool MediaKeysEnabled { get; private set; }



   /// <summary>Solo label for all surfaces and accessible transport names.</summary>
   public string ActionText => IsPlaying ? PauseText : "Play";



   /// <summary>Segoe Fluent Icons transport glyph.</summary>
   public string ActionGlyph => IsPlaying ? "\uE769" : "\uE768";



   /// <summary>Safe fallback after sleep or an unrecognized interruption.</summary>
   public const string OutputAdvice = OutputRecovery.DefaultPrompt;



   /// <summary>Use the same next step in the output row and in the full spoken status.</summary>
   public string OutputPrompt => NeedsOutputCheck ? Recovery.Prompt : string.Empty;



   /// <summary>Select guidance for the current route failure.</summary>
   private OutputRecovery Recovery => OutputRecovery.For(Snapshot.State == PlaybackState.Lost ? Snapshot.DeviceError : 0);



   /// <summary>Describe why playback stopped, including the deliberate recovery step.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(StatusLabel))]
   public partial string Status { get; private set; } = "Ready";



   /// <summary>Keep the state next to elapsed time and the recovery action next to Play.</summary>
   public string StatusLabel => NeedsOutputCheck ? "Paused" : Status;



   /// <summary>Replace the inactive output format until the listener explicitly chooses Play.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(ShowQuality))]
   public partial bool NeedsOutputCheck { get; private set; }



   /// <summary>Keep the output row available for the recovery action.</summary>
   public bool ShowQuality => !NeedsOutputCheck;



   /// <summary>Count only music submitted to the output, including playback while the window is hidden.</summary>
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(ElapsedName))]
   public partial string Elapsed { get; private set; } = "0:00:00";



   /// <summary>Identify the clock to assistive technology without a live announcement every second.</summary>
   public string ElapsedName => "Elapsed listening time " + Elapsed;



   /// <summary>Keep controls available after device loss, but only when the native player loaded.</summary>
   public bool HasEngine => _output is not null;



   /// <summary>Display the requested synthesis quality.</summary>
   private string SourceRate => Snapshot.SourceRate == 96000 ? "96 kHz" : "48 kHz";



   /// <summary>Format the independently negotiated Windows mix in kilohertz.</summary>
   private string MixRate => (Snapshot.MixRate / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);



   /// <summary>Describe the shared-mode mix only after Windows reports it.</summary>
   public string Quality => Snapshot.MixRate switch
   {
      _ when !HasEngine => "Audio engine unavailable",
      0 => $"Source {SourceRate}  ·  32-bit float stereo",
      _ => $"Source {SourceRate} float  ·  Windows\u00A0mix {MixRate}\u00A0kHz",
   };



   /// <summary>Explain the current route, even when the listener has chosen a different rate for next launch.</summary>
   public string QualityHelp
   {
      get
      {
         if(!HasEngine)
         {
            return Status;
         }
         if(NeedsOutputCheck)
         {
            return Recovery.Detail;
         }
         if(Snapshot.MixRate == 0)
         {
            return $"Unda22 generates stereo at {SourceRate}. The Windows mix rate appears when the audio output opens.";
         }
         if(Snapshot.SourceRate == Snapshot.MixRate)
         {
            return $"The Windows mix matches the {SourceRate} source. No sample rate conversion is needed for this output.";
         }
         string conversion = $"Windows resamples the {SourceRate} source to {MixRate} kHz for this output.";
         return Snapshot.MixRate > Snapshot.SourceRate ? conversion + " A higher mix rate adds no detail." : conversion;
      }
   }



   /// <summary>Display whether the last phrase has actually started repeating.</summary>
   [ObservableProperty]
   public partial string HoldLabel { get; private set; } = "Stay here";



   /// <summary>Confirm a pending move while it waits for the next downbeat.</summary>
   [ObservableProperty]
   public partial string MoveLabel { get; private set; } = "Move on";



   /// <summary>Describe the current hold action to both pointer and screen-reader users.</summary>
   [ObservableProperty]
   public partial string HoldHelp { get; private set; } = string.Empty;



   /// <summary>Give a timing estimate only while the output is running.</summary>
   [ObservableProperty]
   public partial string MoveHelp { get; private set; } = string.Empty;



   /// <summary>Return the last submitted musical position and counters.</summary>
   public PlaybackInfo Snapshot { get; private set; }



   /// <summary>Play intentionally on the current default output.</summary>
   public void Play()
   {
      lock(_transport)
      {
         _output?.SetPlaying(true);
         _mediaArmed = _output is not null;
      }
      RefreshPlayback(playRequested: true);
   }



   /// <summary>Pause promptly without changing the listener's volume.</summary>
   public void Pause()
   {
      lock(_transport)
      {
         _output?.SetPlaying(false);
      }
      Refresh();
   }



   /// <summary>A queued media command cannot authorize a new route or resume a suspended session.</summary>
   public void MediaRequest(bool playing)
   {
      lock(_transport)
      {
         PlaybackState expected = playing ? PlaybackState.Paused : PlaybackState.Playing;
         if(_mediaArmed && _output?.Read().State == expected)
         {
            if(playing)
            {
               _output.Resume();
            }
            else
            {
               _output.SetPlaying(false);
            }
         }
      }
      Refresh();
   }



   /// <summary>Stop the native output on the notification thread, before Windows can sleep. Leave all bound properties to Refresh.</summary>
   public void SuspendOutput()
   {
      lock(_transport)
      {
         _mediaArmed = false;
         if(_output?.Read().State == PlaybackState.Playing)
         {
            _output.Interrupt();
         }
      }
   }



   /// <summary>Copy the pre-gain samples ending at the most recent UI snapshot. No endpoint capture.</summary>
   public bool ReadSamples(Span<float> stereo)
   {
      lock(_transport)
      {
         return _output is NativePlayer player && player.ReadSamples(Snapshot.Position, stereo);
      }
   }



   /// <summary>Reflect worker state without driving the sample clock from a timer.</summary>
   public void Refresh() => RefreshPlayback(playRequested: false);



   /// <summary>A failed retry can return the same snapshot before the first poll.</summary>
   private void RefreshPlayback(bool playRequested)
   {
      PlaybackInfo previous = Snapshot;
      bool armed;
      lock(_transport)
      {
         if(_output is null)
         {
            return;
         }
         Snapshot = _output.Read();
         armed = _mediaArmed && Snapshot.State != PlaybackState.Lost;
      }
      _activity?.Observe(Snapshot, Volume, Environment.TickCount64, playRequested);
      UpdateElapsed();
      UpdateDirection(previous.Pending);
      if(previous.Mode != Snapshot.Mode || previous.PendingMode != Snapshot.PendingMode)
      {
         ModeLabel = DescribeMode(false);
      }
      if(ListeningNotes.Changed(previous, Snapshot))
      {
         Notes = ListeningNotes.From(Snapshot);
      }
      IsPlaying = Snapshot.State == PlaybackState.Playing;
      MediaKeysEnabled = armed;
      UpdateOutput(previous, armed);
   }



   /// <summary>Refresh the advice on a changed fault even if the output has stayed closed.</summary>
   private void UpdateOutput(PlaybackInfo previous, bool armed)
   {
      bool wasChecking = NeedsOutputCheck;
      NeedsOutputCheck = Snapshot.State == PlaybackState.Lost || (!armed && Snapshot.Position > 0);
      bool adviceChanged = wasChecking != NeedsOutputCheck || (NeedsOutputCheck &&
         (previous.DeviceError != Snapshot.DeviceError || previous.State != Snapshot.State));
      if(adviceChanged)
      {
         OnPropertyChanged(nameof(OutputPrompt));
      }
      Status = Snapshot.State switch
      {
         _ when NeedsOutputCheck => adviceChanged ? "Playback paused. " + OutputPrompt : Status,
         PlaybackState.Playing when Snapshot.Active != 0 => "Playing",
         PlaybackState.Playing => "Starting",
         _ when Snapshot.Position > 0 => "Paused",
         _ => "Ready",
      };
      bool formatChanged = previous.SourceRate != Snapshot.SourceRate || previous.MixRate != Snapshot.MixRate;
      if(formatChanged)
      {
         OnPropertyChanged(nameof(Quality));
      }
      if(adviceChanged || (formatChanged && !NeedsOutputCheck))
      {
         OnPropertyChanged(nameof(QualityHelp));
      }
   }



   /// <summary>Resolve a request from the last submitted frame independently of transport.</summary>
   private void UpdateDirection(PhraseRequest previous)
   {
      bool playing = Snapshot.State == PlaybackState.Playing;
      bool moving = Snapshot.Pending == PhraseRequest.Move;
      (string label, string help) = Snapshot.Pending switch
      {
         PhraseRequest.Hold when Snapshot.Held == 0 => ("Cancel hold", "Cancel the hold. An echo already in the buffer will still play."),
         PhraseRequest.Flow when Snapshot.Held != 0 => (KeepHoldingText, "Cancel the release. If it’s already buffered, hold the next groove instead."),
         _ when Snapshot.Held != 0 => ("Release", playing
            ? "Return to the build on the next available bar."
            : "Leave this groove and return to the build after you press Play."),
         _ => ("Stay here", playing
            ? "Listen for a descending echo, then this groove repeats with small variations."
            : "Queue a hold. Press Play to hear a descending echo, then variations on this groove."),
      };
      HoldLabel = label;
      MoveLabel = moving ? MoveQueuedText : "Move on";
      MoveHelp = (moving, playing) switch
      {
         (true, false) => "Move queued. Press Play to hear the new bass line and higher melody.",
         (true, true) => "Move queued. Listen for a new bass line and a higher melody on the next available bar.",
         (false, false) => "Queue a new bass line and a higher, offbeat melody. Press Play to hear the change.",
         _ when Snapshot.Active == 0 => "Change the bass and melody on the next available bar once playback starts.",
         _ => "A new bass line and higher melody enter on the next available bar, usually in two to four seconds.",
      };
      HoldHelp = moving ? MoveHelp : help;
      if(previous != Snapshot.Pending)
      {
         StayCommand.NotifyCanExecuteChanged();
         MoveCommand.NotifyCanExecuteChanged();
      }
   }



   /// <summary>Format once per whole second and keep counting past midnight without a second timer.</summary>
   private void UpdateElapsed()
   {
      ulong seconds = Snapshot.SourceRate == 0 ? 0 : Snapshot.Position / Snapshot.SourceRate;
      if(seconds != _elapsedSeconds)
      {
         _elapsedSeconds = seconds;
         Elapsed = string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}");
      }
   }



   /// <summary>One outstanding Move takes precedence over either state of Stay.</summary>
   private bool CanDirect() => HasEngine && Snapshot.Pending != PhraseRequest.Move;



   /// <summary>Request a hold or undo a pending transition at the next safe downbeat.</summary>
   [RelayCommand(CanExecute = nameof(CanDirect))]
   private void Stay()
   {
      bool release = Snapshot.Pending == PhraseRequest.Hold || (Snapshot.Held != 0 && Snapshot.Pending != PhraseRequest.Flow);
      _output?.Request(release ? PhraseRequest.Flow : PhraseRequest.Hold);
      Refresh();
   }



   /// <summary>Ask for exactly one related answer without resetting the performance.</summary>
   [RelayCommand(CanExecute = nameof(CanDirect))]
   private void Move()
   {
      _output?.Request(PhraseRequest.Move);
      Refresh();
   }



   /// <summary>Stop worker threads once, even if the shell also requests Quit.</summary>
   public void Dispose()
   {
      IPlayer? retired;
      lock(_transport)
      {
         retired = _output;
         _output = null;
         _mediaArmed = false;
      }
      _activity?.FlushGain(Volume);
      retired?.Dispose();
      MediaKeysEnabled = false;
      IsPlaying = false;
      ToggleCommand.NotifyCanExecuteChanged();
      ToggleMuteCommand.NotifyCanExecuteChanged();
      StayCommand.NotifyCanExecuteChanged();
      MoveCommand.NotifyCanExecuteChanged();
   }



   /// <summary>Forward a normalized gain without resynthesizing the mix.</summary>
   partial void OnVolumeChanged(double value)
   {
      if(value > 0)
      {
         LastAudibleVolume = value;
      }
      _output?.SetVolume((float)(value / 100));
   }



   /// <summary>Use one command for keyboard, button and media input.</summary>
   [RelayCommand(CanExecute = nameof(HasEngine))]
   private void Toggle()
   {
      if(IsPlaying)
      {
         Pause();
      }
      else
      {
         Play();
      }
   }
}
