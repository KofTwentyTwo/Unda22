/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

namespace Unda22.Core.Tests;

/// <summary>Updates require a known install and must stay within its channel.</summary>
public sealed class UpdateTests
{
   /// <summary>Local builds, a portable archive, mismatched metadata and an untrusted binary remain offline.</summary>
   [Theory]
   [InlineData("Unda22", "stable", "1.0.0", true, true)]
   [InlineData("Unda22", "stable", "1.0.0", false, false)]
   [InlineData("Unda22", "stable", "1.0.0-dev", false, true)]
   [InlineData("Unda22.dev", "dev", "1.0.0", false, true)]
   [InlineData("Unda22.dev", "stable", "1.0.0", false, true)]
   [InlineData(null, null, null, false, true)]
   public void RequiresSignedInstallation(string? package, string? channel, string? version, bool portable, bool trusted)
   {
      Assert.Null(UpdateChannel.Installed(package, channel, version, portable, trusted));
   }



   /// <summary>The release publisher accepts only exact version tags. Keep the client equally strict.</summary>
   [Theory]
   [InlineData("v1.0.0-nightly.20261218", true, false)]
   [InlineData("v1.0.0-beta.10", true, true)]
   [InlineData("v1.0.0-beta.10", false, false)]
   [InlineData("v1.0.0-beta.2", true, false)]
   [InlineData("v1.0.0-beta.1", true, false)]
   [InlineData("v1.0.0", false, false)]
   [InlineData("v1.0.1", true, false)]
   [InlineData("v01.0.1-beta.3", true, false)]
   [InlineData("v1.0.1-beta.03", true, false)]
   [InlineData("v1.0.1.0-beta.3", true, false)]
   [InlineData("v1.0.1-beta.3+build", true, false)]
   [InlineData("1.0.1-beta.3", true, false)]
   public void ComparesPrereleasesNumerically(string tag, bool prerelease, bool accepted)
   {
      var installed = UpdateChannel.Installed("Unda22.dev", "dev", "1.0.0-beta.2", portable: false, trusted: true);
      Assert.NotNull(installed);
      Assert.Equal(accepted, installed.NewerVersion(tag, prerelease) is not null);
   }



   /// <summary>A newer date or higher version in another train must never replace an installed build.</summary>
   [Fact]
   public void SeparatesNightliesFromNumberedPreviews()
   {
      const string Version = "1.0.0-nightly.20261217";
      var installed = UpdateChannel.Installed("Unda22.nightly", "nightly", Version, portable: false, trusted: true);
      Assert.NotNull(installed);
      Assert.NotNull(installed.NewerVersion("v1.0.0-nightly.20261218", prerelease: true));
      Assert.Null(installed.NewerVersion("v1.0.0-nightly.20261216", prerelease: true));
      Assert.Null(installed.NewerVersion("v2.0.0-alpha.1", prerelease: true));
      Assert.Null(installed.NewerVersion("v1.0.0", prerelease: false));
      Assert.Null(UpdateChannel.Installed("Unda22.dev", "dev", Version, portable: false, trusted: true));
      Assert.Equal("unda22-nightly", Distribution.Identity(Version + "+build").Id);
      Assert.Equal("Unda22 Nightly", Distribution.Identity(Version).DisplayName);
      Assert.False(Distribution.IsNightly("1.0.0+branch-nightly.20261217"));
   }



   /// <summary>Stable installs advance only to newer stable versions.</summary>
   [Fact]
   public void KeepsStableSeparate()
   {
      var installed = UpdateChannel.Installed("Unda22", "stable", "1.0.0", portable: false, trusted: true);
      Assert.NotNull(installed);
      Assert.Null(installed.NewerVersion("v2.0.0-rc.1", prerelease: true));
      Assert.Null(installed.NewerVersion("v1.0.0", prerelease: false));
      Assert.Equal("1.1.0", installed.NewerVersion("v1.1.0", prerelease: false)?.ToFullString());
   }
}
