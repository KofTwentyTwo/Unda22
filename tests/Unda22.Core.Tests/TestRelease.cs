/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;


namespace Unda22.Core.Tests;

/// <summary>Keep the real transport code under test. Only the HTTP responses come from fixtures.</summary>
internal sealed class TestRelease : HttpMessageHandler
{
   /// <summary>Map simulated attachment IDs to exact response bytes.</summary>
   private readonly Dictionary<Guid, byte[]> _files = [];



   /// <summary>Control the order of paginated release responses.</summary>
   private readonly List<JsonArray> _pages = [];



   /// <summary>Serve the installer from the selected fixture path.</summary>
   private (Guid Id, string Path)? _installer;



   /// <summary>Stable installer name used by the fixture.</summary>
   public const string Setup = "Unda22-stable-Setup.exe";



   /// <summary>Mutable release metadata for negative cases.</summary>
   public JsonObject Release { get; }



   /// <summary>Change the attachment list independently of the package.</summary>
   public JsonArray Assets => Release["assets"]!.AsArray();



   /// <summary>Inject an HTTP response status.</summary>
   public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;



   /// <summary>Count requests to detect unexpected retries.</summary>
   public int Requests { get; private set; }



   /// <summary>Override the advertised release count.</summary>
   public int? Total { get; set; }



   /// <summary>Simulate a timeout or cancellation after the request reaches the service.</summary>
   public Action? OnRequest { get; set; }



   /// <summary>Inject a change after the first body write.</summary>
   public Action? AfterFirstWrite { get; set; }



   /// <summary>Simulate early termination of the response.</summary>
   public bool Interrupt { get; set; }



   /// <summary>Keep feed metadata and downloadable assets under test control.</summary>
   public TestRelease()
   {
      Release = new JsonObject
      {
         ["id"] = 111,
         ["tag_name"] = "v1.1.0",
         ["target_commitish"] = new string('c', 40),
         ["draft"] = false,
         ["prerelease"] = false,
         ["published_at"] = "2026-12-16T00:00:00Z",
         ["assets"] = new JsonArray(),
      };
      _pages.Add(new JsonArray(Release));

      string[] files = [Setup, "Unda22-stable-Portable.zip", "Unda22-1.1.0-stable-full.nupkg",
         "releases.stable.json", "Unda22-1.1.0-setup.cdx.json", "Unda22-1.1.0-portable.cdx.json",
         "Unda22-1.1.0-full.cdx.json", "Unda22-1.1.0.build.json",
         "Unda22-1.1.0-setup.cdx.sigstore.json", "Unda22-1.1.0-portable.cdx.sigstore.json",
         "Unda22-1.1.0-full.cdx.sigstore.json", "Unda22-1.1.0-provenance.sigstore.json",
         "Unda22-stable.msi", "Unda22-1.1.0-msi.cdx.json", "Unda22-1.1.0-msi.cdx.sigstore.json",
         "Unda22-1.1.0.md", "THIRD-PARTY-NOTICES.txt"];
      foreach(string file in files)
      {
         Add(file, Encoding.UTF8.GetBytes(file));
      }

      Seal();
   }



   /// <summary>Run the fixture hook before serving a response.</summary>
   public void Before(params JsonObject[] entries) => _pages.Insert(0, new JsonArray(entries));



   /// <summary>Substitute a single release input for a negative case.</summary>
   public void Replace(string name, string content)
   {
      _files[Id(name)] = Encoding.UTF8.GetBytes(content);
   }



   /// <summary>Construct a package with controlled contents.</summary>
   public void Bundle(string fault = "valid")
   {
      byte[] package = UpdateBundleTests.Archive(fault);
      using MemoryStream setup = UpdateBundleTests.Envelope(package, fault);
      _files[Id(Setup)] = setup.ToArray();
      Assets[0]!["size"] = setup.Length;
      _files[Id("Unda22-1.1.0-stable-full.nupkg")] = package;
      Assets[2]!["size"] = package.Length;
      Seal();
   }



   /// <summary>Finalize the fixture before exposing it to the client.</summary>
   public void Seal(string extra = "", int skip = 0, Func<string, string>? rewrite = null)
   {
      const string Manifest = "SHA256SUMS";
      string lines = string.Concat(Assets.Select(asset => asset!["name"]!.GetValue<string>())
         .Where(name => !string.Equals(name, Manifest, StringComparison.Ordinal))
         .Skip(skip)
         .Select(name => $"{Digest(_files[Id(name)])}  {name}\n"));
      string content = (rewrite?.Invoke(lines) ?? lines) + extra;
      byte[] bytes = Encoding.UTF8.GetBytes(content);
      if(Assets.Any(asset => string.Equals(asset!["name"]!.GetValue<string>(), Manifest, StringComparison.Ordinal)))
      {
         Replace(Manifest, content);
         Assets.Last()!["size"] = bytes.Length;
      }
      else
      {
         Add(Manifest, bytes);
      }

      SetDigest(bytes);
   }



   /// <summary>Use the same complete set of attachments for the two prerelease channels.</summary>
   public void Preview(string channel, string version)
   {
      Assets.Clear();
      _files.Clear();
      Release["prerelease"] = true;
      Release["tag_name"] = $"v{version}";
      string prefix = $"Unda22.{channel}-{channel}";
      string stem = $"Unda22.{channel}-{version}";
      string[] names = [$"{prefix}-Setup.exe", $"{prefix}-Portable.zip", $"{stem}-{channel}-full.nupkg",
         $"releases.{channel}.json", $"{stem}-setup.cdx.json", $"{stem}-portable.cdx.json",
         $"{stem}-full.cdx.json", $"{stem}.build.json",
         $"{stem}-setup.cdx.sigstore.json", $"{stem}-portable.cdx.sigstore.json",
         $"{stem}-full.cdx.sigstore.json", $"{stem}-provenance.sigstore.json",
         $"{prefix}.msi", $"{stem}-msi.cdx.json", $"{stem}-msi.cdx.sigstore.json",
         $"{stem}.md", "THIRD-PARTY-NOTICES.txt"];
      foreach(string name in names)
      {
         Add(name, Encoding.UTF8.GetBytes(name));
      }
      Seal();
   }



   /// <summary>Build a development asset for channel validation.</summary>
   public void DevelopmentPackage(string? run)
   {
      if(string.IsNullOrWhiteSpace(run))
      {
         Preview("dev", "1.0.0-beta.2");
         return;
      }

      Assets.Clear();
      _files.Clear();
      Release["prerelease"] = true;
      string folder = Path.Combine(run, "download");
      using var feed = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "releases.dev.json")));
      Release["tag_name"] = "v" + feed.RootElement.GetProperty(nameof(Assets))[0].GetProperty("Version").GetString();
      foreach(string path in Directory.EnumerateFiles(folder))
      {
         var file = new FileInfo(path);
         Add(file.Name, []);
         Assets.Last()!["size"] = file.Length;
         if(string.Equals(file.Name, "Unda22.dev-dev-Setup.exe", StringComparison.Ordinal))
         {
            _installer = (Id(file.Name), path);
         }
      }

      // Publish-UndaRelease emits sorted SHA256SUMS lines with LF on every host.
      string[] lines = File.ReadAllLines(Path.Combine(run, "UNSIGNED-SHA256SUMS"));
      string sums = string.Join('\n', lines.OrderBy(line => line[66..], StringComparer.OrdinalIgnoreCase)) + "\n";
      byte[] bytes = Encoding.ASCII.GetBytes(sums);
      Add("SHA256SUMS", bytes);
      SetDigest(bytes);
   }



   /// <summary>Update the published digest independently of the payload.</summary>
   private void SetDigest(byte[] bytes)
   {
      Release["body"] = $"Release notes\n\nCommit `{new string('c', 40)}` / SHA256SUMS `{Digest(bytes)}`";
   }



   /// <summary>Associate a release asset with its simulated download.</summary>
   private void Add(string name, byte[] content)
   {
      var uuid = Guid.NewGuid();
      _files.Add(uuid, content);
      Assets.Add(new JsonObject
      {
         ["name"] = name,
         ["uuid"] = uuid,
         ["size"] = content.Length,
         ["browser_download_url"] = "https://wrong.example/asset",
      });
   }



   /// <summary>Provide the attachment identifier used in the fake feed.</summary>
   private Guid Id(string name)
   {
      return Assets.Single(node => string.Equals(node!["name"]!.GetValue<string>(), name, StringComparison.Ordinal))!["uuid"]!.GetValue<Guid>();
   }



   /// <summary>Compute the digest over the exact fixture bytes.</summary>
   private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));



   /// <summary>Resolve feed requests entirely in memory.</summary>
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      Requests++;
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Null(request.Headers.Authorization);
      Assert.False(request.Headers.Contains("Cookie"));
      Uri uri = Assert.IsType<Uri>(request.RequestUri);
      Assert.Equal("https://git.kof22.com", uri.GetLeftPart(UriPartial.Authority));
      OnRequest?.Invoke();
      var response = new HttpResponseMessage(Status);
      if(uri.AbsolutePath.StartsWith("/attachments/", StringComparison.Ordinal))
      {
         var id = Guid.ParseExact(uri.Segments.Last(), "D");
         Assert.Equal($"/attachments/{id:D}", uri.PathAndQuery);
         if(Interrupt && id == Id(Setup))
         {
            throw new IOException("Test connection closed.");
         }

         if(AfterFirstWrite is { } callback && id == Id(Setup))
         {
            response.Content = new StreamContent(new InterruptedBody(_files[id], callback));
            return Task.FromResult(response);
         }

         response.Content = _installer is { } setup && id == setup.Id
            ? new StreamContent(File.OpenRead(setup.Path))
            : new ByteArrayContent(_files[id]);
      }
      else
      {
         int page = int.Parse(uri.Query.Split('=').Last(), System.Globalization.CultureInfo.InvariantCulture);
         Assert.Equal($"/api/v1/repos/KofTwentyTwo/Unda22/releases?draft=false&limit=20&page={page}", uri.PathAndQuery);
         response.Headers.Add("X-Total-Count", (Total ?? _pages.Sum(entries => entries.Count)).ToString(System.Globalization.CultureInfo.InvariantCulture));
         response.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(_pages[page - 1]));
      }

      return Task.FromResult(response);
   }



   /// <summary>Simulate an incomplete download after headers arrive.</summary>
   private sealed class InterruptedBody(byte[] bytes, Action interrupt) : MemoryStream(bytes)
   {
      /// <summary>Interrupt body consumption during the test.</summary>
      public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
      {
         if(Position != 0)
         {
            interrupt();
         }

         return base.ReadAsync(buffer, cancellationToken);
      }
   }
}
