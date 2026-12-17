/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>One serial control path shared by the player, media keys and tray.</summary>
public interface IPlayer : IDisposable
{
   /// <summary>Signal a play or pause without waiting for a render.</summary>
   void SetPlaying(bool playing);



   /// <summary>Resume only on the previously approved Windows output.</summary>
   void Resume();



   /// <summary>Set linear playback gain independently of the master.</summary>
   void SetVolume(float gain);



   /// <summary>Cancel any pending device activation on suspend.</summary>
   void Interrupt();



   /// <summary>Queue a direction without changing playback, timing or gain.</summary>
   void Request(PhraseRequest direction);



   /// <summary>Read the last transport snapshot without waiting for the device.</summary>
   PlaybackInfo Read();
}
