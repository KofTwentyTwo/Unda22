/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;


namespace Unda22.Core.Tests;

/// <summary>Exercise the Velopack marker and embedded package without launching an installer.</summary>
public sealed class UpdateBundleTests
{
   /// <summary>Keep package metadata separate from binary content.</summary>
   private const string Metadata = "<package xmlns='http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd'><metadata>"
      + "<id>Unda22</id><version>1.1.0</version><channel>stable</channel><mainExe>Unda22.exe</mainExe>"
      + "<rid>win-x64</rid><os>win</os></metadata></package>";



   /// <summary>Use a consistent stable-channel fixture.</summary>
   private static UpdateChannel Stable => UpdateChannel.Installed("Unda22", "stable", "1.0.0", portable: false, trusted: true)!;



   /// <summary>Only the approved embedded bytes go to Velopack.</summary>
   [Fact]
   public async Task ExtractsExactFullPackage()
   {
      byte[] zip = Archive("valid");
      using MemoryStream setup = Envelope(zip, "valid");
      using var payload = new MemoryStream();
      await UpdateBundle.ExtractAsync(setup, payload, Stable, Expected(zip), CancellationToken.None);
      Assert.Equal(0, payload.Position);
      Assert.Equal(zip, payload.ToArray());
   }



   /// <summary>A valid outer download cannot excuse the wrong or ambiguous payload.</summary>
   [Theory]
   [InlineData("missing")]
   [InlineData("ambiguous")]
   [InlineData("early")]
   [InlineData("overflow")]
   [InlineData("short")]
   [InlineData("different")]
   [InlineData("old")]
   [InlineData("channel")]
   [InlineData("rid")]
   [InlineData("exe")]
   [InlineData("id")]
   [InlineData("duplicated")]
   [InlineData("empty")]
   [InlineData("absent")]
   [InlineData("multiple")]
   [InlineData("diverged")]
   [InlineData("noPlayer")]
   public async Task RejectsInconsistentCopy(string fault)
   {
      byte[] zip = Archive(fault);
      using MemoryStream setup = Envelope(zip, fault);
      UpdateOffer offer = Expected(zip);
      if(string.Equals(fault, "different", StringComparison.Ordinal))
      {
         offer = offer with { PackageHash = new string('A', 64) };
      }

      using var payload = new MemoryStream();
      await Assert.ThrowsAsync<InvalidDataException>(() => UpdateBundle.ExtractAsync(setup, payload, Stable, offer, CancellationToken.None));
   }



   /// <summary>Describe the expected package identity for the fixture.</summary>
   private static UpdateOffer Expected(byte[] zip)
   {
      return new UpdateOffer(1, "1.1.0", "", "", "", Guid.NewGuid(), 0, "", zip.Length, Convert.ToHexString(SHA256.HashData(zip)));
   }



   /// <summary>Build an archive without touching an installed application.</summary>
   internal static byte[] Archive(string fault)
   {
      using var buffer = new MemoryStream();
      using(var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
      {
         string xml = fault switch
         {
            "old" => Metadata.Replace("1.1.0", "0.9.0", StringComparison.Ordinal),
            "channel" => Metadata.Replace("stable", "dev", StringComparison.Ordinal),
            "rid" => Metadata.Replace("win-x64", "win-arm64", StringComparison.Ordinal),
            "exe" => Metadata.Replace("Unda22.exe", "Other.exe", StringComparison.Ordinal),
            "id" => Metadata.Replace("<id>Unda22", "<id>Other", StringComparison.Ordinal),
            "duplicated" => Metadata.Replace("</metadata>", "<id>Unda22</id></metadata>", StringComparison.Ordinal),
            "empty" => "",
            _ => Metadata,
         };
         if(fault is not "noPlayer")
         {
            Add(zip, "lib/app/Unda22.exe", "fixture");
         }

         if(fault is not "absent")
         {
            Add(zip, "Unda22.nuspec", xml);
         }

         if(fault is "multiple")
         {
            Add(zip, "Unda22.nuspec", xml);
         }

         Add(zip, "lib/app/sq.version", fault is "diverged" ? xml + " " : xml);
      }

      return buffer.ToArray();
   }



   /// <summary>Write an entry under the exact name being tested.</summary>
   private static void Add(ZipArchive zip, string name, string text)
   {
      using Stream entry = zip.CreateEntry(name).Open();
      entry.Write(Encoding.UTF8.GetBytes(text));
   }



   /// <summary>Wrap test data in the update metadata expected by the reader.</summary>
   internal static MemoryStream Envelope(byte[] zip, string fault)
   {
      // The fixture is an in-memory PE layout. Its bytes are never executed or saved to disk.
      byte[] header = File.ReadAllBytes(typeof(UpdateBundleTests).Assembly.Location);
      using(var image = new PEReader(new MemoryStream(header)))
      {
         int start = image.PEHeaders.SectionHeaders[0].PointerToRawData + 256;
         int offset = fault is "early" ? 0 : header.Length;
         BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(start), fault is "overflow" ? long.MaxValue : offset);
         BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(start + 8), fault is "short" ? zip.Length - 1 : zip.Length);
         byte[] marker = Convert.FromHexString("94F0B17B6893E02937EB34EF53AAE7D42B54F5707EF5D6F57854983E5E94ED7D");
         if(fault is not "missing")
         {
            marker.CopyTo(header, start + 16);
         }

         if(fault is "ambiguous")
         {
            marker.CopyTo(header, start + 96);
         }
      }

      return new MemoryStream([.. header, .. zip]);
   }
}
