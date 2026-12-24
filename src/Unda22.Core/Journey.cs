/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Security.Cryptography;


namespace Unda22.Core;

/// <summary>Bar numbers and accepted directions reproduce the theme without saving audio.</summary>
public sealed record Journey(int Version, ulong Seed, uint Bar, double Gain, uint[] Directions,
   PhraseRequest Pending, StudioTone Active, StudioTone Requested, int Minutes)
{
   public static Journey Fresh(double gain) => new(1, BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))),
      0, double.IsFinite(gain) ? Math.Clamp(gain, 0, 100) : PlayerSettings.DefaultVolume, [], PhraseRequest.None, StudioTone.Original, StudioTone.Original, 0);



   public bool Valid()
   {
      if(Version != 1 || Bar > 43200 || !double.IsFinite(Gain) || Gain is < 0 or > 100 ||
         Directions is null or { Length: > 4096 } || Pending > PhraseRequest.Move ||
         Minutes is < 0 or > 240 || (Minutes != 0 && Bar >= Minutes * 30) ||
         Active is null || Requested is null || Active.Values().Any(Invalid) || Requested.Values().Any(Invalid))
      {
         return false;
      }
      uint previous = 0;
      foreach(uint entry in Directions)
      {
         uint bar = entry >> 2;
         if(bar <= previous || bar >= Bar || (entry & 3) == 0)
         {
            return false;
         }
         previous = bar;
      }
      return true;

      static bool Invalid(int value) => value is < 0 or > 100;
   }
}
