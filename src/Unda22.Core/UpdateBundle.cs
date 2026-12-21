/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;


namespace Unda22.Core;

/// <summary>Bind the signed Velopack 1.2.161 Setup payload to the exact package the listener accepted.</summary>
internal static class UpdateBundle
{
   /// <summary>Locate the embedded package in the installer stub.</summary>
   private static readonly byte[] s_marker = Convert.FromHexString("94F0B17B6893E02937EB34EF53AAE7D42B54F5707EF5D6F57854983E5E94ED7D");



   /// <summary>Copy only the embedded package. Neither the installer nor archive entries are executed.</summary>
   internal static async Task ExtractAsync(Stream setup, Stream destination, UpdateChannel installed, UpdateOffer offer, CancellationToken cancellationToken)
   {
      setup.Position = 0;
      setup.Position = FindPackage(setup, offer.PackageSize);
      destination.SetLength(0);
      destination.Position = 0;
      byte[] buffer = new byte[65536];
      using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
      long remaining = offer.PackageSize;
      while(remaining > 0)
      {
         Memory<byte> chunk = buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining));
         await setup.ReadExactlyAsync(chunk, cancellationToken);
         hash.AppendData(chunk.Span);
         await destination.WriteAsync(chunk, cancellationToken);
         remaining -= chunk.Length;
      }

      Require(string.Equals(Convert.ToHexString(hash.GetHashAndReset()), offer.PackageHash, StringComparison.Ordinal));
      ValidateIdentity(destination, installed, offer.Version);
      destination.Position = 0;
   }



   /// <summary>The two little-endian lengths precede a unique marker. Reject overlap with the signature table.</summary>
   private static long FindPackage(Stream setup, long size)
   {
      using var reader = new PEReader(setup, PEStreamOptions.LeaveOpen);
      PEHeaders headers = reader.PEHeaders;
      DirectoryEntry table = headers.PEHeader!.CertificateTableDirectory;
      long end = table.Size == 0 ? setup.Length : table.RelativeVirtualAddress;
      Require(size > 0 && end <= setup.Length - table.Size);
      long offset = 0;
      long sectionEnd = 0;
      foreach(SectionHeader section in headers.SectionHeaders)
      {
         sectionEnd = Math.Max(sectionEnd, (long)section.PointerToRawData + section.SizeOfRawData);
         ReadOnlySpan<byte> bytes = reader.GetSectionData(section.VirtualAddress).GetContent().AsSpan();
         int index = bytes.IndexOf(s_marker);
         if(index < 0)
         {
            continue;
         }

         Require(index >= 16 && offset == 0 && bytes[(index + 1)..].IndexOf(s_marker) < 0);
         offset = BinaryPrimitives.ReadInt64LittleEndian(bytes[(index - 16)..]);
         Require(offset > 0 && BinaryPrimitives.ReadInt64LittleEndian(bytes[(index - 8)..]) == size);
      }

      Require(offset >= sectionEnd && offset > 0 && offset <= end - size && end - size - offset < 8);
      return offset;
   }



   /// <summary>Match both package metadata copies, the installed identity and the Windows x64 executable.</summary>
   private static void ValidateIdentity(Stream package, UpdateChannel installed, string version)
   {
      using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
      _ = Unique(zip, "lib/app/Unda22.exe");
      byte[] spec = Metadata(Unique(zip, installed.Package + ".nuspec"));
      Require(spec.AsSpan().SequenceEqual(Metadata(Unique(zip, "lib/app/sq.version"))));
      using var stream = new MemoryStream(spec);
      using var reader = XmlReader.Create(stream, new XmlReaderSettings
      {
         DtdProcessing = DtdProcessing.Prohibit,
         XmlResolver = null,
         MaxCharactersInDocument = 65536,
      });
      var root = XElement.Load(reader);
      XNamespace ns = root.Name.Namespace;
      Require(root.Name.LocalName is "package" && root.Elements(ns + "metadata").Count() == 1);
      XElement metadata = root.Element(ns + "metadata")!;
      Match(metadata, "id", installed.Package);
      Match(metadata, "version", version);
      Match(metadata, "channel", installed.Channel);
      Match(metadata, "rid", "win-x64");
      Match(metadata, "os", "win");
      Match(metadata, "mainExe", "Unda22.exe");
   }



   /// <summary>A second case-insensitive match is ambiguous on Windows.</summary>
   private static ZipArchiveEntry Unique(ZipArchive zip, string name)
   {
      ZipArchiveEntry[] hits = [.. zip.Entries.Where(entry => string.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase)).Take(2)];
      Require(hits.Length == 1 && string.Equals(hits[0].FullName, name, StringComparison.Ordinal) && hits[0].Length > 0);
      return hits[0];
   }



   /// <summary>Enforce the same metadata budget as the publishing gate.</summary>
   private static byte[] Metadata(ZipArchiveEntry entry)
   {
      Require(entry.Length <= 65536);
      using Stream input = entry.Open();
      byte[] data = new byte[entry.Length];
      input.ReadExactly(data);
      Require(input.ReadByte() == -1);
      return data;
   }



   /// <summary>Duplicate declarations cannot override the intended release.</summary>
   private static void Match(XElement metadata, string field, string expected)
   {
      XElement[] values = [.. metadata.Elements().Where(element => string.Equals(element.Name.LocalName, field, StringComparison.Ordinal))];
      Require(values.Length == 1 && values[0].Name.Namespace == metadata.Name.Namespace && !values[0].HasElements &&
         string.Equals(values[0].Value, expected, StringComparison.Ordinal));
   }



   /// <summary>Discourage retries with the same corrupted package.</summary>
   private static void Require(bool valid)
   {
      if(!valid)
      {
         throw new InvalidDataException("The embedded package does not match the verified Windows release.");
      }
   }
}
