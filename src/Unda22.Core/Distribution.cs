/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;


namespace Unda22.Core;

/// <summary>Derive the per-user profile from the version embedded in the application.</summary>
public static class Distribution
{
   /// <summary>Only the first prerelease identifier determines the nightly train.</summary>
   internal static bool IsNightly(string version) =>
      version.Split('+', 2)[0].Split('-', 2) is [_, string suffix] && suffix.StartsWith("nightly.", StringComparison.Ordinal);



   /// <summary>Stable, tagged previews and scheduled builds have independent profiles.</summary>
   public static AppInfo Identity(string version)
   {
      ArgumentNullException.ThrowIfNull(version);
      bool nightly = IsNightly(version);
      bool dev = version.Split('+', 2)[0].Contains('-', StringComparison.Ordinal);
      return new AppInfo
      {
         Id = nightly ? "unda22-nightly" : dev ? "unda22-dev" : "unda22",
         DisplayName = nightly ? "Unda22 Nightly" : dev ? "Unda22 Dev" : "Unda22",
         Tagline = "Endless music for your flow state.",
         Description = "Blue Hour unfolds on this PC as you listen. A melody takes shape, the beat holds steady and the music keeps moving.",
         Website = new Uri("https://kof22.com/"),
         RepositoryUrl = new Uri("https://git.kof22.com/KofTwentyTwo/Unda22"),
         Author = "James Maes",
         Copyright = "Copyright © 2026 James Maes (KofTwentyTwo)",
         Brand = new AppBrand { GradientStart = "#264260", GradientEnd = "#101726" },
         Attributions = [new Attribution("KofTwentyTwo AppKit", "MIT"), new Attribution("Windows App SDK", "MIT"),
            new Attribution("CommunityToolkit.Mvvm", "MIT"), new Attribution("H.NotifyIcon and H.NotifyIcon.WinUI", "MIT"),
            new Attribution("Microsoft.Win32.SystemEvents", "MIT"), new Attribution("Velopack", "MIT"),
            new Attribution("Vortice.Windows", "MIT")],
      };
   }
}
