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
   public string Last => Name(16) is { Length: > 0 } third ? third : Name(12);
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



   public string Notes => Name(16).Length > 0 ? $"{First} · {Name(12)} · {Last}" :
      Name(12).Length > 0 ? $"{First} · {Last}" : First;



   public string Guide => Space ? $"I’m leaving the tune out while the bass goes from {Root} to {Turn}." :
      $"Listen for {Notes} on the {Instrument}. Underneath, the bass goes from {Root} to {Turn}.";



   public string Preview => Space ? "Next I’ll give the chords four bars on their own over the beat." :
      $"In the next four bars, follow the {Instrument} on {Notes} over {Root} and {Turn}.";



   /// <summary>Compare the first three pitches, the contour and the instrument.</summary>
   public bool SameFigure(Passage other) => (Word & 0x007fff00) == (other.Word & 0x007fff00);



   private string Name(int shift) => s_names[(Word >> shift) & 15];
}
