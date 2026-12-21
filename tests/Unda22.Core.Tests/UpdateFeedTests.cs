/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit.Abstractions;


namespace Unda22.Core.Tests;

/// <summary>Private reads must reject altered, partial or cross-channel releases before starting an installer.</summary>
public sealed class UpdateFeedTests(ITestOutputHelper output)
{
   /// <summary>Start from a known stable release before mutating the feed.</summary>
   private static UpdateChannel Stable => UpdateChannel.Installed("Unda22", "stable", "1.0.0", portable: false, trusted: true)!;



   /// <summary>Never trust ordering or attachment URLs supplied by the server.</summary>
   [Fact]
   public async Task SelectsHighestAcrossPages()
   {
      using var server = new TestRelease();
      server.Before(Entry(12, "v1.0.1"), Entry(13, "v2.0.0", draft: true), Entry(14, "v1.2.0-beta.1", prerelease: true));
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(Stable, CancellationToken.None);
      Assert.NotNull(offer);
      Assert.Equal("1.1.0", offer.Version);
      Assert.Equal(111, offer.Id);
      Assert.Equal(3, server.Requests);
   }



   /// <summary>Run the same feed rehearsal against the previous signed client and the candidate.</summary>
   [Theory]
   [InlineData("dev", "1.0.0-alpha.7", true)]
   [InlineData("dev", "1.0.0-rc.2", false)]
   [InlineData("nightly", "1.0.0-nightly.20261218", false)]
   [InlineData("stable", "1.0.0", false)]
   public async Task OffersRcTwoOnlyToEarlierDev(string channel, string current, bool eligible)
   {
      string package = channel is "stable" ? "Unda22" : $"Unda22.{channel}";
      var installed = UpdateChannel.Installed(package, channel, current, portable: false, trusted: true);
      Assert.NotNull(installed);
      using var server = new TestRelease();
      server.Preview("dev", "1.0.0-rc.2");
      server.Before(Entry(112, "v1.0.0-rc.3", draft: true, prerelease: true),
         Entry(110, "v1.0.0-nightly.20261218", prerelease: true), Entry(109, "v1.0.0-alpha.7", prerelease: true));
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(installed, CancellationToken.None);
      await using FileStream client = File.OpenRead(typeof(UpdateFeed).Assembly.Location);
      output.WriteLine($"Updater SHA-256 {Convert.ToHexString(await SHA256.HashDataAsync(client))}");
      if(eligible)
      {
         Assert.NotNull(offer);
         Assert.Equal("1.0.0-rc.2", offer.Version);
         Assert.Equal(111, offer.Id);
         Assert.Equal(3, server.Requests);
      }
      else
      {
         Assert.Null(offer);
         Assert.Equal(2, server.Requests);
      }
   }



   /// <summary>An unsupported tag or MSI downgrade must not hide the newest eligible build.</summary>
   [Theory]
   [InlineData("stable", "1.0.0", "1.1.0", "v256.0.0")]
   [InlineData("dev", "1.0.0-alpha.7", "1.0.0-beta.2", "v1.0.0-rc.200")]
   [InlineData("nightly", "1.0.0-nightly.20261217", "1.0.0-nightly.20261218", "v1.0.0-nightly.20270229")]
   [InlineData("nightly", "1.0.0-nightly.20261217", "1.0.0-nightly.20261218", "v1.0.1-nightly.20261217")]
   [InlineData("nightly", "1.0.0-nightly.20261217", "1.0.1-nightly.20261218", "v1.0.2-nightly.20261216")]
   [InlineData("nightly", "1.0.1-nightly.20261217", "1.1.0-nightly.20261217", "v1.1.0-nightly.20261232")]
   public async Task FindsPublishableVersion(string channel, string previous, string expected, string unsupported)
   {
      bool preview = !string.Equals(channel, "stable", StringComparison.Ordinal);
      string package = preview ? $"Unda22.{channel}" : "Unda22";
      var installed = UpdateChannel.Installed(package, channel, previous, portable: false, trusted: true);
      Assert.NotNull(installed);
      using var server = new TestRelease();
      if(preview)
      {
         server.Preview(channel, expected);
      }
      server.Before(Entry(42, unsupported, prerelease: preview));
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(installed, CancellationToken.None);
      Assert.NotNull(offer);
      Assert.Equal(expected, offer.Version);
      Assert.Equal(111, offer.Id);
      Assert.Equal(3, server.Requests);
   }



   /// <summary>The player and MSI builder share the same ordered version examples, including their limits.</summary>
   [Fact]
   public void MatchesWindowsInstallerVersions()
   {
      using Stream cases = typeof(UpdateFeedTests).Assembly.GetManifestResourceStream("windows-versions.json")!;
      using var document = JsonDocument.Parse(cases);
      foreach(string channel in new[] { "stable", "dev", "nightly" })
      {
         bool preview = !string.Equals(channel, "stable", StringComparison.Ordinal);
         string package = preview ? $"Unda22.{channel}" : "Unda22";
         UpdateChannel? installed = null;
         foreach(JsonElement item in document.RootElement.GetProperty(channel).EnumerateArray())
         {
            string version = item.GetString()!;
            if(installed is not null)
            {
               Assert.Equal(version, installed.NewerVersion($"v{version}", preview)?.ToFullString());
            }
            installed = UpdateChannel.Installed(package, channel, version, portable: false, trusted: true);
            Assert.NotNull(installed);
         }
         foreach(JsonElement item in document.RootElement.GetProperty("invalid").EnumerateArray())
         {
            string version = item.GetString()!;
            Assert.Null(UpdateChannel.Installed(package, channel, version, portable: false, trusted: true));
         }
      }
   }



   /// <summary>Once a supported release wins, damaged inventory must stop the check.</summary>
   [Fact]
   public async Task DoesNotFallBackFromDamagedLatestRelease()
   {
      using var server = new TestRelease();
      JsonObject damaged = server.Release.DeepClone().AsObject();
      damaged["id"] = 112;
      damaged["tag_name"] = "v1.2.0";
      server.Before(damaged);
      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAsync<InvalidDataException>(() => feed.FindAsync(Stable, CancellationToken.None));
      Assert.Equal(2, server.Requests);
   }



   /// <summary>Older versions, drafts and other channels never cause attachment reads.</summary>
   [Theory]
   [InlineData("v0.9.0", false, false)]
   [InlineData("v1.0.0", false, false)]
   [InlineData("v1.2.0", true, false)]
   [InlineData("v1.2.0-beta.2", false, true)]
   public async Task StaysCurrent(string tag, bool draft, bool prerelease)
   {
      using var server = new TestRelease();
      server.Release["tag_name"] = tag;
      server.Release["draft"] = draft;
      server.Release["prerelease"] = prerelease;
      using var feed = new UpdateFeed(server);
      Assert.Null(await feed.FindAsync(Stable, CancellationToken.None));
      Assert.Equal(1, server.Requests);
   }



   /// <summary>Cancellation before discovery never contacts the public listing.</summary>
   [Fact]
   public async Task CancelledDiscoveryMakesNoRequest()
   {
      using var server = new TestRelease();
      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.FindAsync(Stable, new CancellationToken(canceled: true)));
      Assert.Equal(0, server.Requests);
   }



   /// <summary>Do not follow a redirect, fall back to another origin or accept partial content.</summary>
   [Theory]
   [InlineData(HttpStatusCode.Redirect)]
   [InlineData(HttpStatusCode.Unauthorized)]
   [InlineData(HttpStatusCode.PartialContent)]
   public async Task RejectsOtherResponses(HttpStatusCode status)
   {
      using var server = new TestRelease { Status = status };
      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAsync<HttpRequestException>(() => feed.FindAsync(Stable, CancellationToken.None));
      Assert.Equal(1, server.Requests);
   }



   /// <summary>Even a correctly hashed partial release is ineligible for installation.</summary>
   [Theory]
   [InlineData("setup.cdx.json")]
   [InlineData("portable.cdx.json")]
   [InlineData("full.cdx.json")]
   [InlineData("msi.cdx.json")]
   [InlineData("msi.cdx.sigstore.json")]
   [InlineData("msi")]
   [InlineData("setup.cdx.sigstore.json")]
   [InlineData("portable.cdx.sigstore.json")]
   [InlineData("full.cdx.sigstore.json")]
   [InlineData("provenance.sigstore.json")]
   public async Task RequiresEveryInventoryAndAttestation(string suffix)
   {
      using var server = new TestRelease();
      string name = suffix is "msi" ? "Unda22-stable.msi" : $"Unda22-1.1.0-{suffix}";
      server.Assets.Remove(server.Assets.Single(asset => string.Equals(asset!["name"]!.GetValue<string>(), name, StringComparison.Ordinal)));
      server.Seal();
      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAsync<InvalidDataException>(() => feed.FindAsync(Stable, CancellationToken.None));
      Assert.Equal(1, server.Requests);
   }



   /// <summary>Verify exact names, unique identifiers, pinned digest and inventory before offering.</summary>
   [Theory]
   [InlineData("missing")]
   [InlineData("renamed")]
   [InlineData("duplicate")]
   [InlineData("empty")]
   [InlineData("oversized")]
   [InlineData("revision")]
   [InlineData("body")]
   [InlineData("manifest")]
   [InlineData("extra")]
   [InlineData("sameVersion")]
   [InlineData("duplicatePage")]
   public async Task RejectsBadMetadata(string change)
   {
      using var server = new TestRelease();
      JsonArray assets = server.Assets;
      switch(change)
      {
         case "missing":
            assets.RemoveAt(1);
            break;
         case "renamed":
            assets[1]!["name"] = "../Setup.exe";
            break;
         case "duplicate":
            assets[1]!["uuid"] = assets[0]!["uuid"]!.DeepClone();
            break;
         case "empty":
            assets[0]!["size"] = 0;
            break;
         case "oversized":
            assets.Last()!["size"] = 50000;
            break;
         case "revision":
            server.Release["target_commitish"] = "main";
            break;
         case "body":
            server.Release["body"] = "No digest";
            break;
         case "manifest":
            server.Replace("SHA256SUMS", "changed");
            break;
         case "extra":
            server.Seal("bad\n");
            break;
         case "sameVersion":
            server.Before(Entry(12, "v1.1.0"));
            break;
         case "duplicatePage":
            server.Before(Entry(111, "v1.0.0"));
            break;
      }

      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAsync<InvalidDataException>(() => feed.FindAsync(Stable, CancellationToken.None));
   }



   /// <summary>Recheck publication before staging in a private, delete-on-close file outside Velopack.</summary>
   [Fact]
   public async Task VerifiedSetupIsTemporary()
   {
      using var server = new TestRelease();
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(Stable, CancellationToken.None);
      Assert.NotNull(offer);
      string path;
      await using(FileStream file = await feed.StageAsync(Stable, offer, CancellationToken.None))
      {
         path = file.Name;
         Assert.EndsWith(".part", path, StringComparison.Ordinal);
         Assert.Equal(0, file.Position);
         Assert.Equal(offer.SetupSize, file.Length);
         using var reader = new StreamReader(file, leaveOpen: true);
         Assert.Equal(TestRelease.Setup, await reader.ReadToEndAsync());
      }

      Assert.False(File.Exists(path));
      Assert.Equal(5, server.Requests);
   }



   /// <summary>Detect interrupted, short, extra and same-size corrupt content before an installer can run.</summary>
   [Theory]
   [InlineData("short")]
   [InlineData("extra")]
   [InlineData("changed")]
   [InlineData("withdrawn")]
   [InlineData("republished")]
   [InlineData("retargeted")]
   [InlineData("uuid")]
   [InlineData("resized")]
   [InlineData("interrupt")]
   [InlineData("cancel")]
   public async Task RejectsBadSetup(string reason)
   {
      using var server = new TestRelease();
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(Stable, CancellationToken.None);
      Assert.NotNull(offer);
      switch(reason)
      {
         case "short":
            server.Replace(TestRelease.Setup, TestRelease.Setup[1..]);
            break;
         case "extra":
            server.Replace(TestRelease.Setup, TestRelease.Setup + "more");
            break;
         case "changed":
            server.Replace(TestRelease.Setup, "X" + TestRelease.Setup[1..]);
            break;
         case "republished":
            server.Replace("Unda22-1.1.0.md", "different notes");
            server.Seal();
            break;
         case "uuid":
            server.Assets[2]!["uuid"] = Guid.NewGuid();
            break;
         case "resized":
            server.Assets[1]!["size"] = 54321;
            break;
         case "retargeted":
            server.Release["target_commitish"] = new string('d', 40);
            server.Release["body"] = server.Release["body"]!.GetValue<string>().Replace(new string('c', 40), new string('d', 40), StringComparison.Ordinal);
            break;
         case "withdrawn":
            server.Release["draft"] = true;
            break;
         case "interrupt":
            server.Interrupt = true;
            await Assert.ThrowsAsync<IOException>(() => feed.StageAsync(Stable, offer, CancellationToken.None));
            return;
         case "cancel":
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.StageAsync(Stable, offer, new CancellationToken(canceled: true)));
            return;
      }

      await Assert.ThrowsAsync<InvalidDataException>(() => feed.StageAsync(Stable, offer, CancellationToken.None));
   }



   /// <summary>Reject truncated pages and an inventory with a valid digest but a missing file.</summary>
   [Theory]
   [InlineData("truncated")]
   [InlineData("count")]
   [InlineData("missingHash")]
   public async Task RequiresCompleteInventory(string reason)
   {
      using var server = new TestRelease();
      switch(reason)
      {
         case "truncated":
            server.Total = 0;
            break;
         case "count":
            server.Total = -1;
            break;
         case "missingHash":
            server.Seal(skip: 1);
            break;
      }

      using var feed = new UpdateFeed(server);
      await Assert.ThrowsAsync<InvalidDataException>(() => feed.FindAsync(Stable, CancellationToken.None));
   }



   /// <summary>Constructing a real client cannot trigger a background check.</summary>
   [Fact]
   public async Task ProductionClientRejectsMissingChannel()
   {
      using var client = new UpdateFeed();
      await Assert.ThrowsAsync<ArgumentNullException>(() => client.FindAsync(null!, CancellationToken.None));
   }



   /// <summary>Exercise the same feed contract against a real package when the delivery harness provides one.</summary>
   [Fact]
   public async Task StagesDevelopmentSetup()
   {
      string? run = Environment.GetEnvironmentVariable("UNDA22_TEST_PACKAGE");
      var installed = UpdateChannel.Installed("Unda22.dev", "dev", "0.0.0-alpha.0.1", portable: false, trusted: true);
      Assert.NotNull(installed);
      using var server = new TestRelease();
      server.DevelopmentPackage(run);
      using var feed = new UpdateFeed(server);
      UpdateOffer? offer = await feed.FindAsync(installed, CancellationToken.None);
      Assert.NotNull(offer);
      await using FileStream file = await feed.StageAsync(installed, offer, CancellationToken.None);
      string digest = Convert.ToHexString(await SHA256.HashDataAsync(file));
      Assert.Equal(offer.SetupHash, digest);
      Assert.Equal(offer.SetupSize, file.Length);
      if(!string.IsNullOrWhiteSpace(run))
      {
         using var package = new MemoryStream();
         await UpdateBundle.ExtractAsync(file, package, installed, offer, CancellationToken.None);
         Assert.Equal(offer.PackageHash, Convert.ToHexString(await SHA256.HashDataAsync(package)));
         if(OperatingSystem.IsWindows())
         {
            WindowsPublisherTests.AssertUnsigned(file);
         }
         output.WriteLine($"Staged {offer.Version} {digest} {offer.PackageHash}");
      }
   }



   /// <summary>Fail after an actual write. Verify removal and a new attempt using the identical approved offer.</summary>
   [Theory]
   [InlineData(true)]
   [InlineData(false)]
   public async Task PartialDownloadIsRemovedAndRetryable(bool cancel)
   {
      using var server = new TestRelease();
      server.Replace(TestRelease.Setup, new string('x', 131072));
      server.Assets[0]!["size"] = 131072;
      server.Seal();
      DirectoryInfo staging = Directory.CreateTempSubdirectory("Unda22-retry-");
      try
      {
         using var interrupted = new CancellationTokenSource();
         using var feed = new UpdateFeed(server, staging.FullName);
         UpdateOffer? offer = await feed.FindAsync(Stable, interrupted.Token);
         Assert.NotNull(offer);
         bool started = false;
         server.AfterFirstWrite = () =>
         {
            FileInfo file = Assert.Single(staging.GetFiles("*.part"));
            using var probe = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Assert.Equal(65536, probe.Length);
            started = true;
            if(cancel)
            {
               interrupted.Cancel();
               interrupted.Token.ThrowIfCancellationRequested();
            }

            throw new IOException("Interrupted response body.");
         };

         if(cancel)
         {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.StageAsync(Stable, offer, interrupted.Token));
         }
         else
         {
            await Assert.ThrowsAsync<IOException>(() => feed.StageAsync(Stable, offer, interrupted.Token));
         }

         Assert.True(started);
         Assert.Empty(staging.EnumerateFileSystemInfos());
         server.AfterFirstWrite = null;
         await using(FileStream complete = await feed.StageAsync(Stable, offer, CancellationToken.None))
         {
            Assert.Equal(131072, complete.Length);
         }

         Assert.Empty(staging.EnumerateFileSystemInfos());
      }
      finally
      {
         staging.Delete(recursive: true);
      }
   }



   /// <summary>Reject every altered name before fetching a payload, even with a valid manifest digest.</summary>
   [Theory]
   [InlineData(false)]
   [InlineData(true)]
   public async Task RejectsMutatedReleaseNames(bool checksum)
   {
      var generator = new Random(22);
      using var reference = new TestRelease();
      string[] insertions = ["../", "\\", "/", "\n", "%2F", " ", "\0", ":", ".", "é"];
      foreach(string insertion in insertions)
      {
         for(int index = 0; index < reference.Assets.Count; ++index)
         {
            string name = reference.Assets[index]!["name"]!.GetValue<string>();
            string changed = name.Insert(generator.Next(name.Length + 1), insertion);
            using var server = new TestRelease();
            if(checksum)
            {
               // The manifest never lists its own hash. Recompute its length and digest after mutation.
               if(name is "SHA256SUMS")
               {
                  continue;
               }
               server.Seal(rewrite: lines => lines.Replace($"  {name}\n", $"  {changed}\n", StringComparison.Ordinal));
            }
            else
            {
               server.Assets[index]!["name"] = changed;
            }
            using var feed = new UpdateFeed(server);
            await Assert.ThrowsAsync<InvalidDataException>(() => feed.FindAsync(Stable, CancellationToken.None));
            Assert.Equal(checksum ? 2 : 1, server.Requests);
         }
      }
   }



   /// <summary>Create a release entry with only the selected fields varied.</summary>
   private static JsonObject Entry(long id, string tag, bool draft = false, bool prerelease = false)
   {
      return new JsonObject
      {
         ["id"] = id,
         ["tag_name"] = tag,
         ["draft"] = draft,
         ["prerelease"] = prerelease,
         ["published_at"] = "2026-12-16T00:00:00Z",
      };
   }
}
