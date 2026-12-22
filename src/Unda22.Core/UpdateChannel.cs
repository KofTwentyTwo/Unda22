/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Text.RegularExpressions;
using Velopack;


namespace Unda22.Core;

/// <summary>The package identity, channel and embedded version must agree before any private request.</summary>
public sealed partial class UpdateChannel
{
   /// <summary>Reject candidates that do not advance the installed version.</summary>
   private readonly SemanticVersion _installed;



   /// <summary>Keep version comparisons within the installed package and channel.</summary>
   private UpdateChannel(string package, string channel, SemanticVersion version)
   {
      Package = package;
      Channel = channel;
      _installed = version;
   }



   /// <summary>Expected Velopack package identity.</summary>
   internal string Package { get; }



   /// <summary>Feed suffix for the installed product.</summary>
   internal string Channel { get; }



   /// <summary>Leave unsigned, loose, mismatched or portable copies on the manual path.</summary>
   public static UpdateChannel? Installed(string? package, string? channel, string? version, bool portable, bool trusted)
   {
      if(portable || !trusted || version is null || Parse(version) is not { } current)
      {
         return null;
      }

      string suffix = Train(current);
      string id = current.IsPrerelease ? $"Unda22.{suffix}" : "Unda22";
      return string.Equals(package, id, StringComparison.Ordinal) && string.Equals(channel, suffix, StringComparison.Ordinal)
         ? new UpdateChannel(id, suffix, current) : null;
   }



   /// <summary>Only rank releases that can be published for this installation.</summary>
   internal SemanticVersion? NewerVersion(string tag, bool prerelease)
   {
      if(!tag.StartsWith('v') || prerelease != _installed.IsPrerelease || Parse(tag[1..]) is not { } candidate)
      {
         return null;
      }

      if(candidate.IsPrerelease != prerelease || !string.Equals(Train(candidate), Channel, StringComparison.Ordinal) || candidate <= _installed)
      {
         return null;
      }

      // At the same major.minor, the Nightly MSI compares the day instead of the patch.
      // Both release labels have already been validated as nightly.yyyyMMdd.
      if(string.Equals(Channel, "nightly", StringComparison.Ordinal) && candidate.Major == _installed.Major && candidate.Minor == _installed.Minor &&
         string.CompareOrdinal(candidate.Release, _installed.Release) <= 0)
      {
         return null;
      }
      return candidate;
   }



   /// <summary>Keep scheduled snapshots separate even when both releases are marked as prereleases.</summary>
   private static string Train(SemanticVersion version) =>
      !version.IsPrerelease ? "stable" : Distribution.IsNightly(version.ToFullString()) ? "nightly" : "dev";



   /// <summary>Mirror Get-UndaRelease and Get-UndaMsiVersion before comparing any feed entries.</summary>
   private static SemanticVersion? Parse(string value)
   {
      if(value.Length >= 96 || !VersionPattern().IsMatch(value) || !SemanticVersion.TryParse(value, out SemanticVersion? parsed) ||
         parsed.Major > byte.MaxValue || parsed.Minor > byte.MaxValue || parsed.Patch > ushort.MaxValue)
      {
         return null;
      }
      if(Distribution.IsNightly(value))
      {
         // Nightly stores the UTC calendar day as the MSI build number.
         return DateOnly.TryParseExact(parsed.Release.AsSpan("nightly.".Length), "yyyyMMdd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateOnly date) && (date.DayNumber - s_epoch.DayNumber) is >= 0 and <= ushort.MaxValue ? parsed : null;
      }
      return parsed.IsPrerelease && parsed.Patch > 64 ? null : parsed;
   }



   /// <summary>Numeric component shared by release version patterns.</summary>
   private const string Number = "(?:0|[1-9][0-9]*)";



   /// <summary>Each preview stage reserves .0.1 through .0.99 followed by .1 through .199.</summary>
   private const string Preview = @"(?:alpha|beta|rc)\.(?:0\.[1-9][0-9]?|[1-9][0-9]?|1[0-9]{2})";



   /// <summary>Origin used to validate the nightly date range.</summary>
   private static readonly DateOnly s_epoch = new(2000, 1, 1);



   /// <summary>Limit input to the version grammar published by the release workflow.</summary>
   [GeneratedRegex(@"\A" + Number + @"\." + Number + @"\." + Number + "(?:-(?:" + Preview + @"|nightly\.[0-9]{8}))?\z", RegexOptions.CultureInvariant, 100)]
   private static partial Regex VersionPattern();
}
