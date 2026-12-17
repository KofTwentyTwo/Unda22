/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Velopack;


namespace Unda22.Core;

/// <summary>On-demand, read-only access to published Unda22 releases. The caller supplies a listener credential.</summary>
public sealed class UpdateFeed : IDisposable
{
   private const string Origin = "https://git.kof22.com";
   private const int PageLimit = 20;
   private const int MaximumReleases = 1000;
   private const int MaximumPageBytes = 1024 * 1024;
   private const int MaximumManifestBytes = 4096;
   private readonly HttpClient _client;
   private readonly string _directory;



   public UpdateFeed()
      : this(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
   {
   }



   internal UpdateFeed(HttpMessageHandler handler, string? directory = null)
   {
      _directory = directory ?? Path.GetTempPath();
      _client = new HttpClient(handler) { BaseAddress = new Uri(Origin), Timeout = TimeSpan.FromSeconds(30) };
   }



   public void Dispose() => _client.Dispose();



   /// <summary>Fetch the exact manifest only for the highest newer version of the installed channel.</summary>
   public async Task<UpdateOffer?> FindAsync(UpdateChannel installed, string token, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(installed);
      ArgumentException.ThrowIfNullOrWhiteSpace(token);
      using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      timeout.CancelAfter(TimeSpan.FromSeconds(45));
      JsonElement? newest = await FindLatestAsync(installed, token, timeout.Token);
      if(newest is null)
      {
         return null;
      }

      var inventory = new UpdateInventory(installed, newest.Value);
      using HttpResponseMessage response = await GetAsync(Attachment(inventory.ManifestId), token, timeout.Token);
      await response.Content.LoadIntoBufferAsync(MaximumManifestBytes, timeout.Token);
      return inventory.Verify(await response.Content.ReadAsByteArrayAsync(timeout.Token));
   }



   /// <summary>Stage untrusted bytes only. The caller must verify Windows trust and the embedded package separately.</summary>
   internal async Task<FileStream> StageAsync(UpdateChannel installed, UpdateOffer offer, string token, CancellationToken cancellationToken, IProgress<int>? progress = null)
   {
      if(await FindAsync(installed, token, cancellationToken) != offer)
      {
         throw new InvalidDataException("The offered update changed or was withdrawn.");
      }

      using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      timeout.CancelAfter(TimeSpan.FromMinutes(10));
      using HttpResponseMessage response = await GetAsync(Attachment(offer.SetupId), token, timeout.Token);
      await using Stream source = await response.Content.ReadAsStreamAsync(timeout.Token);
      FileStream output = TemporaryFile();
      try
      {
         await CopyVerifiedAsync(source, output, offer, progress, timeout.Token);
         output.Position = 0;
         return output;
      }
      catch
      {
         await output.DisposeAsync();
         throw;
      }
   }



   /// <summary>Both downloads and verified payloads stay outside Velopack until restart consent.</summary>
   internal FileStream TemporaryFile()
   {
      string path = Path.Combine(_directory, $"Unda22-{Guid.NewGuid():N}.part");
      return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, bufferSize: 1,
         FileOptions.DeleteOnClose | FileOptions.Asynchronous | FileOptions.SequentialScan);
   }



   private static async Task CopyVerifiedAsync(Stream source, Stream output, UpdateOffer offer, IProgress<int>? progress, CancellationToken cancellationToken)
   {
      using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
      byte[] buffer = new byte[65536];
      long remaining = offer.SetupSize;
      int reported = 0;
      progress?.Report(reported);
      while(true)
      {
         int count = await source.ReadAsync(buffer, cancellationToken);
         if(count == 0)
         {
            break;
         }

         remaining -= count;
         if(remaining < 0)
         {
            throw new InvalidDataException("The installer exceeds its published size.");
         }

         hash.AppendData(buffer, 0, count);
         await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
         int percent = (int)(100 * (offer.SetupSize - remaining) / offer.SetupSize);
         if(percent > reported && percent < 100)
         {
            reported = percent;
            progress?.Report(reported);
         }
      }

      if(remaining != 0 || !string.Equals(offer.SetupHash, Convert.ToHexString(hash.GetHashAndReset()), StringComparison.Ordinal))
      {
         throw new InvalidDataException("The installer is incomplete or differs from the release.");
      }
      progress?.Report(100);
   }



   private async Task<JsonElement?> FindLatestAsync(UpdateChannel installed, string token, CancellationToken cancellationToken)
   {
      var seen = new HashSet<long>();
      var versions = new HashSet<string>(StringComparer.Ordinal);
      SemanticVersion? newest = null;
      JsonElement? selected = null;
      int? total = null;
      for(int page = 1; ; page++)
      {
         string path = FormattableString.Invariant($"/api/v1/repos/KofTwentyTwo/Unda22/releases?draft=false&limit={PageLimit}&page={page}");
         using HttpResponseMessage response = await GetAsync(path, token, cancellationToken);
         int count = ReadCount(response);
         total ??= count;
         await response.Content.LoadIntoBufferAsync(MaximumPageBytes, cancellationToken);
         using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken),
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
         int length = document.RootElement.GetArrayLength();
         if(total != count || length > PageLimit || seen.Count + length > count || (length == 0 && seen.Count < count))
         {
            throw new InvalidDataException("The release list changed or is incomplete.");
         }

         foreach(JsonElement release in document.RootElement.EnumerateArray())
         {
            long id = release.GetProperty("id").GetInt64();
            if(id <= 0 || !seen.Add(id))
            {
               throw new InvalidDataException("Invalid release identifier.");
            }

            if(release.GetProperty("draft").GetBoolean() || !release.GetProperty("published_at").TryGetDateTimeOffset(out _))
            {
               continue;
            }

            string tag = release.GetProperty("tag_name").GetString() ?? "";
            SemanticVersion? version = installed.NewerVersion(tag, release.GetProperty("prerelease").GetBoolean());
            if(version is null)
            {
               continue;
            }

            if(!versions.Add(tag))
            {
               throw new InvalidDataException("Repeated release tag.");
            }

            if(newest is null || version > newest)
            {
               newest = version;
               selected = release.Clone();
            }
         }

         if(seen.Count == total)
         {
            return selected;
         }
      }
   }



   private static int ReadCount(HttpResponseMessage response)
   {
      if(!response.Headers.TryGetValues("X-Total-Count", out IEnumerable<string>? values) ||
         !int.TryParse(values.SingleOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ||
         count is < 0 or > MaximumReleases)
      {
         throw new InvalidDataException("Missing or invalid release count.");
      }

      return count;
   }



   private static string Attachment(Guid id) => $"/attachments/{id:D}";



   private async Task<HttpResponseMessage> GetAsync(string path, string token, CancellationToken cancellationToken)
   {
      using var request = new HttpRequestMessage(HttpMethod.Get, path);
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
      HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
      if(response.StatusCode == HttpStatusCode.OK)
      {
         return response;
      }

      response.Dispose();
      throw new HttpRequestException("The private update feed is unavailable.");
   }
}
