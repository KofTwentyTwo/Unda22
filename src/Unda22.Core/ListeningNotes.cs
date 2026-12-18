/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Two quiet lines in the player and a listening guide on demand.</summary>
public readonly record struct ListeningNotes(string Now, string Next, string Detail)
{
   /// <summary>Reserve room at the listener's text scale before playback starts.</summary>
   public const string NowMeasure = "The melody answers itself";



   /// <summary>Allow longer directions to wrap without moving the transport.</summary>
   public const string NextMeasure = "We’ll vary it until you release";



   /// <summary>The submitted position is exclusive. Its final frame belongs to the preceding bar.</summary>
   internal static ulong Bar(PlaybackInfo info)
   {
      ulong frames = info.Position - Math.Min(info.Position, info.PhraseOrigin);
      return (frames == 0 ? 0 : frames - 1) / (info.SourceRate == 96000 ? 192000u : 96000u);
   }



   /// <summary>The one-bar echo shifts held passages off the original clock. Follow their submitted cues.</summary>
   internal static bool Changed(PlaybackInfo before, PlaybackInfo after) =>
      before.CurrentMusic != after.CurrentMusic || before.UpcomingMusic != after.UpcomingMusic ||
      before.Pending != after.Pending || before.Held != after.Held || before.Answering != after.Answering ||
      before.PhraseOrigin != after.PhraseOrigin || (after.Held == 0 && Bar(before) / 4 != Bar(after) / 4);



   /// <summary>Read the submitted passage. A request supersedes even a fully written continuation.</summary>
   public static ListeningNotes From(PlaybackInfo info)
   {
      var here = new Passage(info.CurrentMusic);
      var ahead = new Passage(info.UpcomingMusic);
      ulong section = Bar(info) / 4;
      string now = info.Held != 0 ? "Holding this groove" : info.Answering != 0 ? "New bass and melody" :
         !here.Present ? "The opening pulse" : Describe(here, section, info.PhraseOrigin == 0);
      return info.Pending switch
      {
         PhraseRequest.Hold when info.Held != 0 => new(now, "Stay with this groove", "I’ll keep this groove going. If the release is already buffered, I’ll hold the next groove instead."),
         PhraseRequest.Flow when info.Held == 0 => new(now, "Keep the set moving", "I’ll keep the set moving. If the echo is already buffered, you’ll hear it first."),
         PhraseRequest.Hold => new(now, "I’ll echo this groove", "On the next available bar I’ll echo the last chord, then circle this phrase with small changes."),
         PhraseRequest.Flow => new(now, "Back to the build", "I’ll let the written music carry on at the next available bar."),
         PhraseRequest.Move => new(now, "A new bass and a high reply", "On the next available bar I’ll change the bass and answer it with a higher, offbeat figure."),
         _ when info.Held != 0 && here.Present && ahead.Present => new(
            $"Holding · {here.Bass}",
            ahead.Space ? "Just the pulse and chords" : $"{ahead.Voice} on {ahead.Notes}",
            $"{Guide(here, ahead, 0)} Release lets the set move on."),
         _ when info.Held != 0 => new(now, NextMeasure, "I’m keeping these chords and the pulse. Listen for little changes inside the tune. Release lets the set move on."),
         _ when !here.Present || !ahead.Present => new(now, "Listen for the first pluck", "Blue Hour starts with a plucked figure over a moving bass. Play to follow the set."),
         _ => new(now, Anticipate(here, ahead, section, info.Answering != 0), Guide(here, ahead, section)),
      };
   }



   /// <summary>When a figure repeats, point out a different part of the same four bars.</summary>
   private static string Describe(Passage music, ulong section, bool opening)
   {
      if(music.Space)
      {
         return "Just the pulse and chords";
      }
      return (section % 5) switch
      {
         0 when opening && section == 0 => "Follow the opening pluck",
         0 => $"{music.Voice} on {music.Notes}",
         1 when music.Energy == 7 => "At the crest of the build",
         1 when music.HighLead => "Two octaves of lead",
         1 when music.Replies => NowMeasure,
         1 => music.BassLine,
         2 when music.Breath => "Space in the last bar",
         2 when music.HighPluck => "Plucks an octave apart",
         3 => $"{music.Voice} over {music.Backing}",
         4 when music.Ticks == 2 => "Hear the quick ticks?",
         4 when music.Replies => NowMeasure,
         _ when music.Rises => $"{music.Voice} lifts to {music.Last}",
         _ when music.Falls => $"{music.Voice} falls to {music.Last}",
         _ => $"{music.Voice} on {music.Notes}",
      };
   }



   /// <summary>Prefer a genuine change of part or register over a routine change of bass.</summary>
   private static string Anticipate(Passage here, Passage ahead, ulong section, bool answering)
   {
      if(answering)
      {
         return section == 0 ? "One more reply, then space" : $"Back to the set over {ahead.Root}";
      }
      if(ahead.Space)
      {
         return "Four bars without the tune";
      }
      if(here.Space)
      {
         return $"I’ll bring the {ahead.Instrument} back";
      }
      if(here.Lead != ahead.Lead)
      {
         return ahead.Lead ? $"I’ll bring in the lead on {ahead.First}" : "I’ll let the pluck take over";
      }
      if(here.Ticks != ahead.Ticks)
      {
         return ahead.Ticks > here.Ticks ? "I’ll add ticks between beats" : "I’ll thin out the drums";
      }
      if(here.HighLead != ahead.HighLead)
      {
         return ahead.HighLead ? "A high octave joins the lead" : "I’ll drop the high lead";
      }
      if(here.HighPluck != ahead.HighPluck)
      {
         return ahead.HighPluck ? "A higher pluck joins in" : "I’ll drop the high pluck";
      }
      if(here.Replies != ahead.Replies)
      {
         return ahead.Replies ? "The lead answers itself" : "Just one bar of lead";
      }
      return (section % 5) switch
      {
         _ when ahead.Energy > here.Energy => "I’ll lift the groove a little",
         _ when ahead.Energy < here.Energy => "I’ll ease the groove back",
         0 when ahead.Breath && !here.Breath => "I’ll leave the last bar open",
         0 when here.ChangesThird(ahead) => $"Third note · {here.Third} to {ahead.Third}",
         0 when !string.Equals(here.Turn, ahead.Root, StringComparison.Ordinal) => $"I’ll take the bass to {ahead.Root}",
         1 when ahead.Breath => "A bar for the chords to ring",
         2 or 3 when here.TradesNotes(ahead) => $"{here.Second} and {here.Third} trade places",
         2 when here.SameFigure(ahead) && !string.Equals(here.Root, ahead.Root, StringComparison.Ordinal) => $"Same figure over {ahead.Root}",
         2 => $"Listen for {ahead.Notes}",
         3 when ahead.Rises => $"The {ahead.Instrument} climbs to {ahead.Last}",
         3 when ahead.Falls => $"The {ahead.Instrument} falls to {ahead.Last}",
         4 => ahead.BassLine,
         _ => $"{ahead.Voice} starting on {ahead.First}",
      };
   }



   /// <summary>Connect the two scored passages. During a hold only the submitted music can change the guide.</summary>
   private static string Guide(Passage here, Passage ahead, ulong section)
   {
      string bass = here.SteadyBass ? $"the bass stays on {here.Root}" : $"the bass moves from {here.Bass}";
      string current = here switch
      {
         { Space: true } => $"With the tune out of the way, {bass}.",
         { Breath: true } when section % 3 == 2 => $"The {here.Instrument} plays {here.Notes} over {here.Backing}, then leaves the last bar clear.",
         _ when section % 3 == 1 => $"The {here.Instrument} plays {here.Notes} while {bass}.",
         _ => $"Listen for {here.Notes} on the {here.Instrument} as {bass}.",
      };
      return current + " " + Continuation(here, ahead);
   }



   /// <summary>Describe a shared motif before naming a new one. Never infer a pitch from a rest.</summary>
   private static string Continuation(Passage here, Passage ahead)
   {
      if(ahead.Space)
      {
         return ahead.SteadyBass ? $"Next the bass holds {ahead.Root} for four bars without the tune." :
            $"Next I’ll leave the tune out for four bars as the bass moves from {ahead.Bass}.";
      }
      if(here.Space)
      {
         return $"Next the {ahead.Instrument} returns with {ahead.Notes} over {ahead.Backing}.";
      }
      if(here.SameNotes(ahead))
      {
         return here.Lead != ahead.Lead ? $"Next the {ahead.Instrument} picks up those notes over {ahead.Backing}." :
            $"I’ll play the same notes over {ahead.Backing} in the next four bars.";
      }
      if(here.Lead != ahead.Lead)
      {
         return $"I’ll pass the tune to the {ahead.Instrument} for {ahead.Notes} over {ahead.Backing}.";
      }
      if(here.ChangesThird(ahead))
      {
         return $"Next I’ll keep {ahead.First} · {ahead.Second} and change the third note to {ahead.Third} over {ahead.Backing}.";
      }
      if(here.TradesNotes(ahead))
      {
         return $"Hear {here.Second} and {here.Third} trade places in {ahead.Notes} over {ahead.Backing}.";
      }
      return $"Next, follow {ahead.Notes} on the {ahead.Instrument} over {ahead.Backing}.";
   }
}
