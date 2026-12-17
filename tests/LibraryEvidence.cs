/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Unda22.Core;
using Xunit.Abstractions;


namespace Unda22;

/// <summary>Identify the actual managed and native files loaded by this test process.</summary>
internal static class LibraryEvidence
{
   /// <summary>Open the engine without starting an audio stream. Only filenames and digests leave the process.</summary>
   internal static void Write(ITestOutputHelper output, Assembly? graphics = null)
   {
      using var player = new PlayerViewModel(22, 0, 96000);
      Assert.Equal(96000u, player.Snapshot.SourceRate);
      Assert.Equal(0u, player.Snapshot.Active);
      using var process = Process.GetCurrentProcess();
      ProcessModuleCollection modules = process.Modules;
      Record(output, typeof(PlayerViewModel).Assembly.Location);
      foreach(string name in new[] { "unda22_player.dll", "unda22_engine.dll" })
      {
         ProcessModule loaded = Assert.Single(modules.Cast<ProcessModule>(),
            module => string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase));
         Record(output, loaded.FileName);
      }
      if(graphics is not null)
      {
         Record(output, graphics.Location);
      }
   }



   /// <summary>Reject fallback resolution to a different build directory before reading its bytes.</summary>
   private static void Record(ITestOutputHelper output, string path)
   {
      string name = Path.GetFileName(path);
      Assert.Equal(Path.Combine(AppContext.BaseDirectory, name), path, ignoreCase: true);
      using FileStream stream = File.OpenRead(path);
      output.WriteLine($"{name} {Convert.ToHexString(SHA256.HashData(stream))}");
   }
}
