/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using System.Security.Cryptography;


namespace Unda22.Core.Tests;

/// <summary>Use a real Microsoft-signed .NET runtime as the Windows trust control.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsPublisherTests
{
   /// <summary>Check rejection before an unsigned file can be treated as trusted.</summary>
   internal static void AssertUnsigned(FileStream file)
   {
      Assert.Throws<CryptographicException>(() => WindowsPublisher.Verify(file, offline: true));
   }



   /// <summary>Verify bytes through the same open, delete-on-close handle used by the private downloader.</summary>
   [Fact]
   public void AuthenticatesTheStagedFile()
   {
      using FileStream original = File.OpenRead(typeof(object).Assembly.Location);
      string trusted = WindowsPublisher.Verify(original, offline: true);
      Assert.NotEmpty(trusted);
      using var feed = new UpdateFeed();
      using FileStream staged = feed.TemporaryFile();
      original.Position = 0;
      original.CopyTo(staged);
      staged.Position = 0;
      Assert.Equal(trusted, WindowsPublisher.Verify(staged, offline: true));

      // The bytes in the DOS stub are hashed but have no bearing on the executable layout.
      staged.Position = 80;
      int value = staged.ReadByte();
      staged.Position = 80;
      staged.WriteByte((byte)(value ^ 1));
      staged.Position = 0;
      Assert.Throws<CryptographicException>(() => WindowsPublisher.Verify(staged, offline: true));
   }



   /// <summary>The unsigned assembly under test cannot authorize installation.</summary>
   [Fact]
   public void RejectsUnsignedBuilds()
   {
      using FileStream unsigned = File.OpenRead(typeof(WindowsPublisherTests).Assembly.Location);
      Assert.Throws<CryptographicException>(() => WindowsPublisher.Verify(unsigned, offline: false));
   }
}
