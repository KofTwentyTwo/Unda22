/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Decode one four-bar word from unda22_cue. Pitch classes use C = 1 and zero for a rest.</summary>
internal readonly record struct Passage(uint Word)
{
   /// <summary>Pitch classes in native cue order with zero reserved for silence.</summary>
   private static readonly string[] s_names = ["", "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];



   /// <summary>A complete cue is available for this passage.</summary>
   public bool Present => Word != 0;



   /// <summary>Bass at the start of the four bars.</summary>
   public string Root => Name(0);



   /// <summary>Bass at the midpoint of the passage.</summary>
   public string Turn => Name(4);



   /// <summary>Opening pitch of the foreground figure.</summary>
   public string First => Name(8);



   /// <summary>Next pitch when the figure continues.</summary>
   public string Second => Name(12);



   /// <summary>Final pitch of the three-note preview.</summary>
   public string Third => Name(16);



   /// <summary>Last available reply to the opening pitch.</summary>
   public string Last => Third.Length > 0 ? Third : Second;



   /// <summary>The foreground leaves this passage empty.</summary>
   public bool Space => First.Length == 0;



   /// <summary>The preview finishes above its opening register.</summary>
   public bool Rises => (Word & (1u << 20)) != 0;



   /// <summary>The preview finishes below its opening register.</summary>
   public bool Falls => (Word & (1u << 21)) != 0;



   /// <summary>The lead supplies the foreground notes.</summary>
   public bool Lead => (Word & (1u << 22)) != 0;



   /// <summary>The lead appears in more than one bar.</summary>
   public bool Replies => (Word & (1u << 23)) != 0;



   /// <summary>The last bar leaves room before the next passage.</summary>
   public bool Breath => (Word & (1u << 24)) != 0;



   /// <summary>An upper octave reinforces the lead.</summary>
   public bool HighLead => (Word & (1u << 25)) != 0;



   /// <summary>An upper octave reinforces the pluck.</summary>
   public bool HighPluck => (Word & (1u << 26)) != 0;



   /// <summary>Encoded subdivision density for the rhythm description.</summary>
   public uint Ticks => (Word >> 27) & 3;



   /// <summary>Quantized intensity from the high three bits.</summary>
   public uint Energy => Word >> 29;



   /// <summary>Instrument label at the beginning of a caption.</summary>
   public string Voice => Lead ? "Lead" : "Pluck";



   /// <summary>Instrument name inside a sentence.</summary>
   public string Instrument => Lead ? "lead" : "pluck";



   /// <summary>Join only the available pitches for the guide.</summary>
   public string Notes => Third.Length > 0 ? $"{First} · {Second} · {Third}" :
      Second.Length > 0 ? $"{First} · {Second}" : First;



   /// <summary>The bass holds its pitch across the midpoint.</summary>
   public bool SteadyBass => string.Equals(Root, Turn, StringComparison.Ordinal);



   /// <summary>Describe the bass movement without repeating a held pitch.</summary>
   public string Bass => SteadyBass ? Root : $"{Root} to {Turn}";



   /// <summary>Name the supporting pitches together.</summary>
   public string Backing => SteadyBass ? Root : $"{Root} and {Turn}";



   /// <summary>Present the bass as a standalone cue.</summary>
   public string BassLine => SteadyBass ? $"Bass on {Root}" : $"Bass from {Bass}";



   /// <summary>The cue reports note names, not absolute octaves or exact timing.</summary>
   public bool SameNotes(Passage other) => Second.Length > 0 && (Word & 0xfff00) == (other.Word & 0xfff00);



   /// <summary>Two full three-note figures share their opening and land on different notes.</summary>
   public bool ChangesThird(Passage other) => Third.Length > 0 && other.Third.Length > 0 &&
      (Word & 0xff00) == (other.Word & 0xff00) && !string.Equals(Third, other.Third, StringComparison.Ordinal);



   /// <summary>The second and third notes exchange places, even if the first also changes.</summary>
   public bool TradesNotes(Passage other) => Third.Length > 0 && other.Third.Length > 0 &&
      !string.Equals(Second, Third, StringComparison.Ordinal) && string.Equals(Second, other.Third, StringComparison.Ordinal) &&
      string.Equals(Third, other.Second, StringComparison.Ordinal);



   /// <summary>Compare the first three pitches, the contour and the instrument.</summary>
   public bool SameFigure(Passage other) => (Word & 0x007fff00) == (other.Word & 0x007fff00);



   /// <summary>Decode a pitch name from its four-bit slot in the phrase summary.</summary>
   private string Name(int shift) => s_names[(Word >> shift) & 15];
}
