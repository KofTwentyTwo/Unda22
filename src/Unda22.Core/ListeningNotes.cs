/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Describe the submitted phrase, even after a hold has changed its place in the score.</summary>
public readonly record struct ListeningNotes(string Now, string Next)
{
   private static readonly string[] s_boundaries =
   [
      "8 bars to the next phrase", "7 bars to the next phrase", "6 bars to the next phrase", "5 bars to the next phrase",
      "4 bars to the next phrase", "3 bars to the next phrase", "2 bars to the next phrase", "1 bar to the next phrase",
   ];



   /// <summary>At 120 BPM each four-beat bar takes two seconds. The planner owns the next eight-bar turn.</summary>
   public static ListeningNotes From(PlaybackInfo info)
   {
      string now = info.Held != 0 ? "Holding this groove" : (info.MusicalEvent >> 24) switch
      {
         0 => "The opening pulse",
         < 80 => "Space between the notes",
         < 133 => "A steady, rolling groove",
         < 205 => "The melody comes forward",
         _ => "Near the crest of the build",
      };
      string next = info.Pending switch
      {
         PhraseRequest.Hold => "Hold this phrase at the turn",
         PhraseRequest.Flow => "Return to the longer flow",
         PhraseRequest.Move => "A new eight-bar answer",
         _ when info.Held != 0 => "Small variations until you release",
         _ => s_boundaries[info.Position / (info.SourceRate == 96000 ? 192000u : 96000u) % 8],
      };
      return new ListeningNotes(now, next);
   }
}
