/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>The planner accepts a direction and a listening mode on the same downbeat.</summary>
public enum PhraseRequest : uint
{
   /// <summary>No change is pending.</summary>
   None,



   /// <summary>Keep the current phrase in circulation.</summary>
   Hold,



   /// <summary>Release a hold without changing listening mode.</summary>
   Flow,



   /// <summary>Request a fresh eight-bar answer.</summary>
   Move,



   /// <summary>Restore the written lead without releasing a hold.</summary>
   ModeFlow,



   /// <summary>Leave space in the lead while the rhythm section continues.</summary>
   ModeDeepFocus,



   /// <summary>Leave the pulse and chords under a sparse lead.</summary>
   ModeLessMelody,
}
