/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22;

/// <summary>Drive the shipping view model from submitted snapshots without opening a Windows endpoint.</summary>
internal sealed class LayoutSample : IPlayer
{
   /// <summary>Start with a long direction label and the full source and Windows mix readout.</summary>
   internal PlaybackInfo Snapshot { get; set; } = new()
   {
      SourceRate = 96000,
      MixRate = 44100,
      Active = 1,
      MusicalEvent = 155u << 24,
      Pending = PhraseRequest.Move,
      Mode = PhraseRequest.ModeFlow,
   };



   /// <inheritdoc/>
   public PlaybackInfo Read() => Snapshot;



   /// <inheritdoc/>
   public void SetPlaying(bool playing) => Snapshot = Snapshot with { State = playing ? PlaybackState.Playing : PlaybackState.Paused };



   /// <inheritdoc/>
   public void Request(PhraseRequest direction) => Snapshot = direction is PhraseRequest.ModeFlow or PhraseRequest.ModeDeepFocus or PhraseRequest.ModeLessMelody
      ? Snapshot with { PendingMode = direction == Snapshot.Mode ? PhraseRequest.None : direction }
      : Snapshot with { Pending = direction };



   /// <inheritdoc/>
   public void SetVolume(float gain) { }



   /// <inheritdoc/>
   public void Resume() => SetPlaying(true);



   /// <inheritdoc/>
   public void Interrupt() => SetPlaying(false);



   /// <inheritdoc/>
   public void Dispose() { }
}
