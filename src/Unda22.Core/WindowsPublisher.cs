/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;


namespace Unda22.Core;

/// <summary>Obtain the publisher from the signer actually verified by Windows, using the already-open file.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsPublisher
{
   private const uint NoUserInterface = 2;
   private const uint FileChoice = 1;
   private const uint VerifyState = 1;
   private const uint CloseState = 2;
   private const uint CacheOnly = 0x1000;
   private const uint NoRevocation = 0x10;
   private const uint CheckChainExceptRoot = 0x80;
   private const uint DisableMd2AndMd4 = 0x2000;



   /// <summary>Allow cache-only detection at startup. Require chain revocation checks on explicit update requests.</summary>
   internal static unsafe string Verify(FileStream stream, bool offline)
   {
      var policy = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
      fixed(char* path = stream.Name)
      {
         var file = new TrustFile
         {
            Size = (uint)sizeof(TrustFile),
            Path = path,
            Handle = stream.SafeFileHandle.DangerousGetHandle(),
         };
         var data = new TrustData
         {
            Size = (uint)sizeof(TrustData),
            Interface = NoUserInterface,
            Choice = FileChoice,
            File = &file,
            Action = VerifyState,
            Flags = DisableMd2AndMd4 | (offline ? CacheOnly | NoRevocation : CheckChainExceptRoot),
         };
         try
         {
            Require(WinVerifyTrust(-1, &policy, &data) == 0 && data.State != 0);
            nint provider = WTHelperProvDataFromStateData(data.State);
            Require(provider != 0);
            nint signer = WTHelperGetProvSignerFromChain(provider, 0, 0, 0);
            Require(signer != 0);
            nint certificate = WTHelperGetProvCertFromChain(signer, 0);
            Require(certificate != 0);
            // CRYPT_PROVIDER_CERT starts with cbStruct and an aligned PCCERT_CONTEXT.
            nint context = Marshal.ReadIntPtr(certificate, IntPtr.Size);
            Require(context != 0);
            using var leaf = new X509Certificate2(context);
            return Convert.ToHexString(SHA256.HashData(leaf.SubjectName.RawData));
         }
         finally
         {
            data.Action = CloseState;
            _ = WinVerifyTrust(-1, &policy, &data);
            GC.KeepAlive(stream);
         }
      }
   }



   private static void Require(bool condition)
   {
      if(!condition)
      {
         throw new CryptographicException("Windows could not verify the executable's publisher.");
      }
   }



   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static unsafe partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);



   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperProvDataFromStateData(nint state);



   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperGetProvSignerFromChain(nint provider, uint signer, int counterSigner, uint counterIndex);



   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperGetProvCertFromChain(nint signer, uint index);



   [StructLayout(LayoutKind.Sequential)]
   private unsafe struct TrustFile
   {
      internal uint Size;
      internal char* Path;
      internal nint Handle;
      internal nint KnownSubject;
   }



   [StructLayout(LayoutKind.Sequential)]
   private unsafe struct TrustData
   {
      internal uint Size;
      internal nint PolicyCallback;
      internal nint SipData;
      internal uint Interface;
      internal uint Revocation;
      internal uint Choice;
      internal TrustFile* File;
      internal uint Action;
      internal nint State;
      internal nint Url;
      internal uint Flags;
      internal uint Context;
      internal nint SignatureSettings;
   }
}
