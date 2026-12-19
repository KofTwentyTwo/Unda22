/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;


namespace Unda22.Core;

/// <summary>One copy of the player ABI snapshot. Mix fields are unknown when the endpoint is closed.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PlaybackInfo(
   ulong Position,
   ulong Underruns,
   ulong LateRenders,
   uint BufferedFrames,
   PlaybackState State,
   uint SourceRate,
   uint MixRate,
   uint MixChannels,
   uint MixBits,
   int DeviceError,
   uint Active,
   uint Held,
   PhraseRequest Pending,
   uint MusicalEvent,
   uint Answering = 0,
   ulong PhraseOrigin = 0,
   uint CurrentMusic = 0,
   uint UpcomingMusic = 0,
   PhraseRequest Mode = PhraseRequest.ModeFlow,
   PhraseRequest PendingMode = PhraseRequest.None);
