/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;
using Xunit.Abstractions;


namespace Unda22.Core.Tests;

/// <summary>Prove a local or prerelease build cannot reuse a stable profile or activation event.</summary>
public sealed class DistributionTests(ITestOutputHelper output)
{
   /// <summary>Bind the results to the libraries that ran in this test host.</summary>
   [Fact]
   public void ReportsLoadedLibraries() => LibraryEvidence.Write(output);



   /// <summary>The commit suffix is provenance, independent of the selected channel.</summary>
   [Theory]
   [InlineData("1.0.0+1234567", "unda22", "UNDA22_DATA_DIR", "Unda22")]
   [InlineData("1.0.0-alpha.2+1234567", "unda22-dev", "UNDA22_DEV_DATA_DIR", "Unda22 Dev")]
   [InlineData("1.0.0-dev", "unda22-dev", "UNDA22_DEV_DATA_DIR", "Unda22 Dev")]
   [InlineData("1.0.0-nightly.20261218+1234567", "unda22-nightly", "UNDA22_NIGHTLY_DATA_DIR", "Unda22 Nightly")]
   public void IsolatesBuilds(string version, string expected, string variable, string title)
   {
      AppInfo info = Distribution.Identity(version);
      Assert.Equal(expected, info.Id);
      Assert.Equal("https://git.kof22.com/KofTwentyTwo/Unda22", info.RepositoryUrl?.AbsoluteUri);
      Assert.Equal("https://kof22.com/", info.Website?.AbsoluteUri);
      Assert.Equal("Endless music for your flow state.", info.Tagline);
      Assert.Contains("Blue Hour", info.Description, StringComparison.Ordinal);
      string[] components = ["KofTwentyTwo AppKit", "Windows App SDK", "CommunityToolkit.Mvvm",
         "H.NotifyIcon and H.NotifyIcon.WinUI", "Microsoft.Win32.SystemEvents", "Velopack", "Vortice.Windows"];
      Assert.Equal(components, info.Attributions.Select(credit => credit.Name), StringComparer.Ordinal);
      Assert.All(info.Attributions, credit => Assert.Equal("MIT", credit.License));
      Assert.Equal(variable, info.DataDirectoryVariable);
      Assert.Equal(title, info.DisplayName);
      Assert.Equal("Assets/Brand/app.ico", info.Brand.IconIcoPath);
      Assert.Equal("Assets/Brand/app-icon.svg", info.Brand.IconSvgPath);
   }
}
