/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core;

/// <summary>Decode one four-bar word from unda22_cue. Pitch classes use C = 1 and zero for a rest.</summary>
internal readonly record struct Passage(uint Word)
{
   private static readonly string[] s_names = ["", "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];



   public bool Present => Word != 0;
   public string Root => Name(0);
   public string Turn => Name(4);
   public string First => Name(8);
   public string Second => Name(12);
   public string Third => Name(16);
   public string Last => Third.Length > 0 ? Third : Second;
   public bool Space => First.Length == 0;
   public bool Rises => (Word & (1u << 20)) != 0;
   public bool Falls => (Word & (1u << 21)) != 0;
   public bool Lead => (Word & (1u << 22)) != 0;
   public bool Replies => (Word & (1u << 23)) != 0;
   public bool Breath => (Word & (1u << 24)) != 0;
   public bool HighLead => (Word & (1u << 25)) != 0;
   public bool HighPluck => (Word & (1u << 26)) != 0;
   public uint Ticks => (Word >> 27) & 3;
   public uint Energy => Word >> 29;
   public string Voice => Lead ? "Lead" : "Pluck";
   public string Instrument => Lead ? "lead" : "pluck";



   public string Notes => Third.Length > 0 ? $"{First} · {Second} · {Third}" :
      Second.Length > 0 ? $"{First} · {Second}" : First;
   public bool SteadyBass => string.Equals(Root, Turn, StringComparison.Ordinal);
   public string Bass => SteadyBass ? Root : $"{Root} to {Turn}";
   public string Backing => SteadyBass ? Root : $"{Root} and {Turn}";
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



   private string Name(int shift) => s_names[(Word >> shift) & 15];
}
