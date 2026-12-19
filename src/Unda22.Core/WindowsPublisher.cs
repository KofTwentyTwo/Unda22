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
   /// <summary>Avoid platform prompts during background verification.</summary>
   private const uint NoUserInterface = 2;



   /// <summary>Select the file member of the native trust union.</summary>
   private const uint FileChoice = 1;



   /// <summary>Retain trust state long enough to inspect the signer.</summary>
   private const uint VerifyState = 1;



   /// <summary>Release the provider state after inspection.</summary>
   private const uint CloseState = 2;



   /// <summary>Keep offline checks on local trust data.</summary>
   private const uint CacheOnly = 0x1000;



   /// <summary>Avoid an online revocation lookup in offline mode.</summary>
   private const uint NoRevocation = 0x10;



   /// <summary>Check the chain up to the trusted root.</summary>
   private const uint CheckChainExceptRoot = 0x80;



   /// <summary>Reject obsolete digest algorithms during verification.</summary>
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



   /// <summary>Stop verification if the trust provider cannot establish the signer.</summary>
   private static void Require(bool condition)
   {
      if(!condition)
      {
         throw new CryptographicException("Windows could not verify the executable's publisher.");
      }
   }



   /// <summary>Ask Windows to validate the file and manage the trust state.</summary>
   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static unsafe partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);



   /// <summary>Read provider data while the trust state is still open.</summary>
   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperProvDataFromStateData(nint state);



   /// <summary>Select the signer chain from the verified provider data.</summary>
   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperGetProvSignerFromChain(nint provider, uint signer, int counterSigner, uint counterIndex);



   /// <summary>Read the signer certificate from the selected chain.</summary>
   [LibraryImport("wintrust.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint WTHelperGetProvCertFromChain(nint signer, uint index);



   /// <summary>Match the native file descriptor passed to the trust provider.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private unsafe struct TrustFile
   {
      /// <summary>Native descriptor length in bytes.</summary>
      internal uint Size;



      /// <summary>Path supplied for file identification.</summary>
      internal char* Path;



      /// <summary>Keep verification bound to the open file.</summary>
      internal nint Handle;



      /// <summary>Optional subject type supplied to the trust provider.</summary>
      internal nint KnownSubject;
   }



   /// <summary>Keep native trust options and the returned state in ABI order.</summary>
   [StructLayout(LayoutKind.Sequential)]
   private unsafe struct TrustData
   {
      /// <summary>Size of the complete trust request.</summary>
      internal uint Size;



      /// <summary>Reserved policy callback pointer.</summary>
      internal nint PolicyCallback;



      /// <summary>Optional subject interface data.</summary>
      internal nint SipData;



      /// <summary>Control whether the trust provider may show UI.</summary>
      internal uint Interface;



      /// <summary>Revocation policy for this verification.</summary>
      internal uint Revocation;



      /// <summary>Identify which subject descriptor follows.</summary>
      internal uint Choice;



      /// <summary>Pointer to the open file descriptor.</summary>
      internal TrustFile* File;



      /// <summary>Request verification or state cleanup.</summary>
      internal uint Action;



      /// <summary>Provider handle retained until cleanup.</summary>
      internal nint State;



      /// <summary>Optional provider URL reference.</summary>
      internal nint Url;



      /// <summary>Verification options selected for this operation.</summary>
      internal uint Flags;



      /// <summary>Native trust execution context.</summary>
      internal uint Context;



      /// <summary>Optional signature selection settings.</summary>
      internal nint SignatureSettings;
   }
}
