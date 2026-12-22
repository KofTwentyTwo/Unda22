/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;


namespace Unda22.Core;

/// <summary>Match the public release layout and digest emitted by Publish-UndaRelease.</summary>
internal sealed class UpdateInventory
{
   /// <summary>Allowed characters for revision and checksum fields.</summary>
   private static readonly SearchValues<char> s_hex = SearchValues.Create("0123456789ABCDEFabcdef");



   /// <summary>Published checksum asset required for each release.</summary>
   private const string Manifest = "SHA256SUMS";



   /// <summary>Bind asset names to attachment IDs and declared lengths.</summary>
   private readonly Dictionary<string, (Guid Id, long Size)> _assets = new(StringComparer.Ordinal);



   /// <summary>Forge release identity used when rechecking an offer.</summary>
   private readonly long _id;



   /// <summary>Version extracted from the matching tag.</summary>
   private readonly string _version;



   /// <summary>Expected installer name for this channel.</summary>
   private readonly string _setup;



   /// <summary>Expected full package for this version.</summary>
   private readonly string _full;



   /// <summary>Source commit bound to the release evidence.</summary>
   private readonly string _revision;



   /// <summary>Digest advertised in the release metadata.</summary>
   private readonly string _digest;



   /// <summary>Resolve the package and verification assets from one release.</summary>
   internal UpdateInventory(UpdateChannel installed, JsonElement release)
   {
      _id = release.GetProperty("id").GetInt64();
      _version = release.GetProperty("tag_name").GetString()![1..];
      string stem = $"{installed.Package}-{_version}";
      string prefix = $"{installed.Package}-{installed.Channel}";
      _setup = $"{prefix}-Setup.exe";
      _full = $"{stem}-{installed.Channel}-full.nupkg";
      var expected = new HashSet<string>(StringComparer.Ordinal)
      {
         $"{prefix}.msi", $"{stem}-msi.cdx.json", $"{stem}-msi.cdx.sigstore.json",
         _setup, _full, $"{prefix}-Portable.zip", $"releases.{installed.Channel}.json",
         $"{stem}-setup.cdx.json", $"{stem}-portable.cdx.json", $"{stem}-full.cdx.json",
         $"{stem}-setup.cdx.sigstore.json", $"{stem}-portable.cdx.sigstore.json",
         $"{stem}-full.cdx.sigstore.json", $"{stem}-provenance.sigstore.json",
         $"{stem}.build.json", $"{stem}.md", "THIRD-PARTY-NOTICES.txt", Manifest,
      };
      var identifiers = new HashSet<Guid>();
      foreach(JsonElement asset in release.GetProperty("assets").EnumerateArray())
      {
         string name = asset.GetProperty("name").GetString() ?? "";
         Guid id = asset.GetProperty("uuid").GetGuid();
         long size = asset.GetProperty("size").GetInt64();
         if(!expected.Remove(name) || id == Guid.Empty || !identifiers.Add(id) || size is <= 0 or > 536870912)
         {
            throw new InvalidDataException("Invalid or duplicated release attachment.");
         }

         _assets.Add(name, (id, size));
      }

      if(expected.Count != 0 || _assets[Manifest].Size > 4096)
      {
         throw new InvalidDataException("Incomplete release or oversized manifest.");
      }

      (_revision, _digest) = ReadDigest(release);
   }



   /// <summary>Only a UUID can become a download path.</summary>
   internal Guid ManifestId => _assets[Manifest].Id;



   /// <summary>Require a digest for every expected name exactly once.</summary>
   internal UpdateOffer Verify(byte[] manifest)
   {
      if(manifest.Length != _assets[Manifest].Size || !string.Equals(_digest, Convert.ToHexString(SHA256.HashData(manifest)), StringComparison.Ordinal))
      {
         throw new InvalidDataException("The checksum file differs from the published digest.");
      }

      var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
      string[] lines = Encoding.ASCII.GetString(manifest).Split('\n');
      foreach(string line in lines.AsSpan(0, lines.Length - 1))
      {
         if(line.Length < 67 || line[64] != ' ' || line[65] != ' ' || !IsHex(line.AsSpan(0, 64)) ||
            !_assets.ContainsKey(line[66..]) || line.AsSpan(66).SequenceEqual(Manifest) || !hashes.TryAdd(line[66..], line[..64]))
         {
            throw new InvalidDataException("Invalid checksum record.");
         }
      }

      if(lines[^1].Length != 0 || hashes.Count != _assets.Count - 1)
      {
         throw new InvalidDataException("Missing checksum record.");
      }

      // Names are restricted by the product allowlist. Sorting ignores incidental API ordering.
      string inventory = string.Concat(_assets.OrderBy(item => item.Key, StringComparer.Ordinal)
         .Select(item => FormattableString.Invariant($"{item.Key} {item.Value.Id:D} {item.Value.Size}\n")));
      string identity = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(inventory)));
      return new UpdateOffer(_id, _version, _revision, _digest, identity, _assets[_setup].Id, _assets[_setup].Size,
         hashes[_setup], _assets[_full].Size, hashes[_full]);
   }



   /// <summary>Read the revision and digest from the published release metadata.</summary>
   private static (string Revision, string Digest) ReadDigest(JsonElement release)
   {
      string revision = release.GetProperty("target_commitish").GetString() ?? "";
      string text = release.GetProperty("body").GetString() ?? "";
      string footer = text[(text.LastIndexOf('\n') + 1)..];
      string prefix = $"Commit `{revision}` / SHA256SUMS `";
      if(revision.Length != 40 || !IsHex(revision) || footer.Length != prefix.Length + 65 ||
         !footer.StartsWith(prefix, StringComparison.Ordinal) || !footer.EndsWith('`') || !IsHex(footer.AsSpan(prefix.Length, 64)))
      {
         throw new InvalidDataException("Invalid release provenance or checksum reference.");
      }

      return (revision, footer[prefix.Length..^1]);
   }



   /// <summary>Reject characters outside the digest alphabet before conversion.</summary>
   private static bool IsHex(ReadOnlySpan<char> value) => !value.ContainsAnyExcept(s_hex);
}
