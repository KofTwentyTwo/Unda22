/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Windows.Input;


namespace Unda22;

/// <summary>Exercise long labels and a three-digit volume in the same view. No commands run in the fixture.</summary>
public sealed partial class LayoutSample : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
   public ListeningNotes Notes { get; } = ListeningNotes.From(new PlaybackInfo { MusicalEvent = 155u << 24 });
   public string Status { get; } = "Playing";
   public string HoldLabel { get; } = "Keep holding";
   public string MoveLabel { get; } = "Move queued";
   public string ActionText { get; } = "Pause";
   public string ActionGlyph { get; } = "\uE769";
   public string MuteLabel { get; } = "Mute";
   public string VolumeGlyph { get; } = "\uE995";
   public string VolumeLabel => FormattableString.Invariant($"{Volume:0}%");
   public string Quality { get; } = "Source 96 kHz float  ·  Windows\u00A0mix 44.1\u00A0kHz";
   [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
   [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(VolumeLabel))]
   public partial double Volume { get; set; } = 100;
   public ICommand? StayCommand { get; }
   public ICommand? MoveCommand { get; }
   public ICommand? ToggleCommand { get; }
   public ICommand? ToggleMuteCommand { get; }
}
