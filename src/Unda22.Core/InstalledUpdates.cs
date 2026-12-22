/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.Versioning;
using System.Security.Cryptography;
using KofTwentyTwo.AppKit.Logging;
using Velopack;


namespace Unda22.Core;

/// <summary>Offer an update only to the signed installed player. Keep all disk and network work off the UI thread.</summary>
[SupportedOSPlatform("windows")]
public sealed class InstalledUpdates
{
   /// <summary>Installation paths captured before update discovery.</summary>
   private readonly UpdateInstallation _local;



   /// <summary>Release train eligible for this installed build.</summary>
   private readonly UpdateChannel _channel;



   /// <summary>Signing identity established from the local binaries.</summary>
   private readonly string _publisher;



   /// <summary>Trust check shared by local and downloaded files.</summary>
   private readonly Func<FileStream, bool, string> _verify;



   /// <summary>Keep the installation identity and signature verifier together for each offer.</summary>
   private InstalledUpdates(UpdateInstallation local, UpdateChannel channel, string publisher, Func<FileStream, bool, string> verify)
   {
      _local = local;
      _channel = channel;
      _publisher = publisher;
      _verify = verify;
   }



   /// <summary>Cache-only discovery never requires network access.</summary>
   public static InstalledUpdates? Open(UpdateInstallation local, IActivityLog log)
   {
      InstalledUpdates? updates = Open(local, WindowsPublisher.Verify);
      if(updates is null)
      {
         log.Warning("Updates · Could not verify this installation. Installed update checks are off.");
      }
      return updates;
   }



   /// <summary>Enable updates only for a supported installation with matching signed files.</summary>
   internal static InstalledUpdates? Open(UpdateInstallation local, Func<FileStream, bool, string> verify)
   {
      if(local.Portable || string.IsNullOrEmpty(local.Player) || string.IsNullOrEmpty(local.Helper) || string.IsNullOrEmpty(local.Packages) ||
         !string.Equals(local.InstalledVersion, local.BuildVersion, StringComparison.Ordinal))
      {
         return null;
      }

      try
      {
         using FileStream player = File.OpenRead(local.Player);
         using FileStream helper = File.OpenRead(local.Helper);
         string publisher = verify(player, true);
         bool trusted = string.Equals(publisher, verify(helper, true), StringComparison.Ordinal);
         var channel = UpdateChannel.Installed(local.Package, local.Channel, local.InstalledVersion, local.Portable, trusted);
         return channel is null ? null : new InstalledUpdates(local, channel, publisher, verify);
      }
      catch(Exception error) when(error is IOException or UnauthorizedAccessException or CryptographicException)
      {
         return null;
      }
   }



   /// <summary>Installed version used as the update baseline.</summary>
   internal string? Version => _local.InstalledVersion;



   /// <summary>Check the installed publisher before making an anonymous request.</summary>
   internal Task<UpdateOffer?> FindAsync(UpdateFeed feed, CancellationToken cancellationToken)
   {
      return Task.Run(async () =>
      {
         using FileStream player = File.OpenRead(_local.Player);
         CheckPublisher(player);
         UpdateOffer? offer = await feed.FindAsync(_channel, cancellationToken);
         if(offer is not null)
         {
            string path = Path.Combine(_local.Packages, PackageName(offer));
            if(Path.Exists(path))
            {
               await using FileStream cached = OpenPackage(path);
               await VerifyAsync(cached, offer, cancellationToken);
            }
         }
         return offer;
      }, cancellationToken);
   }



   /// <summary>Resume on the caller's dispatcher for each decision. Staging does not confer permission to install.</summary>
   internal async Task<UpdateResult> ApplyAsync(UpdateFeed feed, UpdateOffer offer,
      Func<UpdateOffer, UpdateStep, Task<bool>> confirm, Action<VelopackAsset> launch, CancellationToken cancellationToken, IProgress<int>? progress = null)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if(!await confirm(offer, UpdateStep.Download))
      {
         return UpdateResult.Deferred;
      }

      await using FileStream package = await Task.Run(async () =>
      {
         await using FileStream setup = await feed.StageAsync(_channel, offer, cancellationToken, progress);
         CheckPublisher(setup);
         FileStream payload = feed.TemporaryFile();
         try
         {
            await UpdateBundle.ExtractAsync(setup, payload, _channel, offer, cancellationToken);
            return payload;
         }
         catch
         {
            await payload.DisposeAsync();
            throw;
         }
      }, cancellationToken);

      cancellationToken.ThrowIfCancellationRequested();
      if(!await confirm(offer, UpdateStep.Restart))
      {
         return UpdateResult.Deferred;
      }

      return await Task.Run(async () =>
      {
         if(await feed.FindAsync(_channel, cancellationToken) != offer)
         {
            throw new InvalidDataException("The verified update changed or was withdrawn.");
         }

         using FileStream helper = File.OpenRead(_local.Helper);
         CheckPublisher(helper);
         return await HandOffAsync(package, offer, launch, cancellationToken);
      }, cancellationToken);
   }



   /// <summary>Reject a signer change before handing the package to the installer.</summary>
   private void CheckPublisher(FileStream file)
   {
      if(!string.Equals(_publisher, _verify(file, false), StringComparison.Ordinal))
      {
         throw new CryptographicException("The verified Windows publisher has changed.");
      }
   }



   /// <summary>Check exactly the file that the installed channel will hand to Velopack.</summary>
   private string PackageName(UpdateOffer offer) => $"{_channel.Package}-{offer.Version}-{_channel.Channel}-full.nupkg";



   /// <summary>Never replace an existing package. Hold a read lock through the helper launch.</summary>
   private async Task<UpdateResult> HandOffAsync(Stream package, UpdateOffer offer, Action<VelopackAsset> launch, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      Directory.CreateDirectory(_local.Packages);
      string name = PackageName(offer);
      string path = Path.Combine(_local.Packages, name);
      if(!Path.Exists(path))
      {
         string temporary = path + $".{Guid.NewGuid():N}.part";
         var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
         try
         {
            await using(output)
            {
               await package.CopyToAsync(output, cancellationToken);
            }
            await using(FileStream staged = OpenPackage(temporary))
            {
               await VerifyAsync(staged, offer, cancellationToken);
            }
            File.Move(temporary, path);
         }
         finally
         {
            File.Delete(temporary);
         }
      }

      await using FileStream published = OpenPackage(path);
      await VerifyAsync(published, offer, cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      var asset = new VelopackAsset
      {
         PackageId = _channel.Package,
         Version = SemanticVersion.Parse(offer.Version),
         Type = VelopackAssetType.Full,
         FileName = name,
         Size = offer.PackageSize,
         SHA256 = offer.PackageHash,
      };
      try
      {
         launch(asset);
         return UpdateResult.Restarting;
      }
      catch(Exception error) when(error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
      {
         return UpdateResult.LaunchFailed;
      }
   }



   /// <summary>Do not follow a redirect when inspecting a package left by an earlier attempt.</summary>
   private static FileStream OpenPackage(string path)
   {
      FileAttributes attributes = File.GetAttributes(path);
      if(attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.Directory))
      {
         throw new UpdatePackageConflictException();
      }
      return File.OpenRead(path);
   }



   /// <summary>Verify the opened package against the approved offer before staging.</summary>
   private static async Task VerifyAsync(FileStream package, UpdateOffer offer, CancellationToken cancellationToken)
   {
      if(File.GetAttributes(package.Name).HasFlag(FileAttributes.ReparsePoint) || package.Length != offer.PackageSize ||
         !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(package, cancellationToken)), offer.PackageHash, StringComparison.Ordinal))
      {
         throw new UpdatePackageConflictException();
      }
   }
}
