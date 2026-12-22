/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Reflection;
using KofTwentyTwo.AppKit;


namespace Unda22;

/// <summary>Read the channel, update version and visible build details from one player assembly.</summary>
internal sealed class PlayerBuild
{
   /// <summary>Read the displayed build identity from the running assembly.</summary>
   internal PlayerBuild(Assembly assembly)
   {
      string? identity = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
      string[]? parts = identity?.Split('+', 2);
      Version = parts?[0];
      Product = Distribution.Identity(Version ?? "1.0.0-dev");
      string revision = parts is [_, { Length: > 0 } hash] ? hash[..Math.Min(9, hash.Length)] : "local";
      string? date = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(field => field.Key is "UndaPublishDate")?.Value;
      string publication = date is null ? "Unpublished" : "Published " + date;
      Label = $"Version {Version ?? "dev"}  ·  Build {revision}\n{publication}";
   }



   /// <summary>Version before the source revision suffix.</summary>
   internal string? Version { get; }



   /// <summary>Resolve the distribution identity for this build.</summary>
   internal AppInfo Product { get; }



   /// <summary>Combine version, revision and publication date for display.</summary>
   internal string Label { get; }
}
