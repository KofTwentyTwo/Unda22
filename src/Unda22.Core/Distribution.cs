/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;


namespace Unda22.Core;

/// <summary>Derive the per-user profile from the version embedded in the application.</summary>
public static class Distribution
{
   /// <summary>Local builds and all prereleases share only the development profile.</summary>
   public static AppInfo Identity(string version)
   {
      ArgumentNullException.ThrowIfNull(version);
      return version.Split('+', 2)[0].Contains('-', StringComparison.Ordinal)
         ? new AppInfo { Id = "unda22-dev", DisplayName = "Unda22 Dev" }
         : new AppInfo { Id = "unda22", DisplayName = "Unda22" };
   }
}
