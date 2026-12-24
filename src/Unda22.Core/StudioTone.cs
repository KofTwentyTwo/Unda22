/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json.Serialization;


namespace Unda22.Core;

/// <summary>All fields are required. No device, gain, tempo or random state crosses this boundary.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StudioTone(int Energy, int Melody, int Warmth, int Depth, int Complexity, int Evolution, int Emotion, int Familiarity)
{
   public static StudioTone Original { get; } = new(50, 50, 50, 50, 50, 50, 50, 50);



   public int[] Values() => [Energy, Melody, Warmth, Depth, Complexity, Evolution, Emotion, Familiarity];



   public ulong Pack()
   {
      ulong result = 0;
      int shift = 0;
      foreach(int value in Values())
      {
         if(value is < 0 or > 100)
         {
            throw new InvalidDataException("Studio controls range from 0 to 100.");
         }
         result |= (ulong)value << shift;
         shift += 8;
      }
      return result;
   }
}
