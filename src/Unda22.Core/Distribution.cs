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
      bool dev = version.Split('+', 2)[0].Contains('-', StringComparison.Ordinal);
      return new AppInfo
      {
         Id = dev ? "unda22-dev" : "unda22",
         DisplayName = dev ? "Unda22 Dev" : "Unda22",
         Tagline = "Music for deep focus",
         Description = "Blue Hour is a continuous progressive house performance generated on this PC. Each session takes a different path.",
         Website = new Uri("https://kof22.com/"),
         RepositoryUrl = new Uri("https://git.kof22.com/KofTwentyTwo/Unda22"),
         Author = "James Maes",
         Copyright = "Copyright © 2026 James Maes (KofTwentyTwo)",
         Brand = new AppBrand { GradientStart = "#264260", GradientEnd = "#101726" },
         Attributions = [new Attribution("KofTwentyTwo AppKit", "MIT"), new Attribution("Windows App SDK", "MIT"),
            new Attribution("CommunityToolkit.Mvvm", "MIT"), new Attribution("Vortice.Windows", "MIT")],
      };
   }
}
