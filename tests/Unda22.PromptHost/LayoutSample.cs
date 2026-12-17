/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Windows.Input;


namespace Unda22;

/// <summary>Exercise long labels and a three-digit volume in the same view. No commands run in the fixture.</summary>
public sealed class LayoutSample : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
   public string Status { get; } = "Playing";
   public string HoldLabel { get; } = "Keep holding";
   public string MoveLabel { get; } = "Move queued";
   public string ActionText { get; } = "Pause";
   public string ActionGlyph { get; } = "\uE769";
   public string MuteLabel { get; } = "Mute";
   public string VolumeGlyph { get; } = "\uE995";
   public string VolumeLabel { get; } = "100%";
   public string Quality { get; } = "48 kHz float  ·  Windows\u00A0mix 44.1\u00A0kHz";
   public double Volume { get; set; } = 100;
   public ICommand? StayCommand { get; }
   public ICommand? MoveCommand { get; }
   public ICommand? ToggleCommand { get; }
   public ICommand? ToggleMuteCommand { get; }
}
