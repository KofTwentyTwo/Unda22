/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.RegularExpressions;
using Velopack;


namespace Unda22.Core;

/// <summary>The package identity, channel and embedded version must agree before any private request.</summary>
public sealed partial class UpdateChannel
{
   private readonly SemanticVersion _installed;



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



   /// <summary>Match the tag grammar used by Get-UndaRelease and order versions numerically.</summary>
   internal SemanticVersion? NewerVersion(string tag, bool prerelease)
   {
      if(!tag.StartsWith('v') || prerelease != _installed.IsPrerelease || Parse(tag[1..]) is not { } candidate)
      {
         return null;
      }

      return candidate.IsPrerelease == prerelease && string.Equals(Train(candidate), Channel, StringComparison.Ordinal) &&
         candidate > _installed ? candidate : null;
   }



   /// <summary>Keep scheduled snapshots separate even when both releases are marked as prereleases.</summary>
   private static string Train(SemanticVersion version) =>
      !version.IsPrerelease ? "stable" : Distribution.IsNightly(version.ToFullString()) ? "nightly" : "dev";



   private static SemanticVersion? Parse(string value)
   {
      return value.Length < 96 && VersionPattern().IsMatch(value) && SemanticVersion.TryParse(value, out SemanticVersion? parsed)
         ? parsed : null;
   }



   private const string Number = "(?:0|[1-9][0-9]*)";
   private const string Identifier = "(?:" + Number + "|[0-9]*[A-Za-z-][0-9A-Za-z-]*)";

   [GeneratedRegex(@"\A" + Number + @"\." + Number + @"\." + Number + "(?:-" + Identifier + @"(?:\." + Identifier + @")*)?\z", RegexOptions.CultureInvariant, 100)]
   private static partial Regex VersionPattern();
}
