# Parser scope and regression campaigns

Reviewed 16 December 2026 for the headless harness and private study. The CLI accepts `--smoke` or `--pcm SEED SECONDS`. Tests reject missing, unknown and extra arguments, signs, overflow, zero duration, excessive duration and fractional input. The C boundary receives a version, an opaque handle, a seed, a sample buffer and counts. Contract tests cover nulls, maximum frame counts, short buffers and ownership. The native runtime parses no user content. The developer export tool supplies generated PCM and the resulting FLAC to local FFmpeg tools.

## Release boundaries

Treat the private origin and downloaded metadata as untrusted. The [update tests](../../tests/Unda22.Core.Tests/UpdateFeedTests.cs) use an in-memory HTTP handler, a dummy credential and a fresh directory. Seed 22 generates 90 mutations across the nine allowed release attachment names. No invalid name may trigger any attachment request. Other cases cover duplicate IDs, changed revisions, wrong channels, noncanonical versions, stale manifests, oversized metadata, interrupted writes and retry. Check the 1 MiB page, 1,000 record, 4 KiB checksum and 512 MiB per-asset bounds when changing the format. No staged bytes are executed.

The [archive tests](../../tests/PackageBytes.Tests.ps1) generate entries with seed 22 and eight path or alias prefixes. Require rejection before extraction. Other cases replace all three metadata copies together, insert duplicate fields, omit the license, change dependency bytes or remove a required file. The XML gate prohibits DTDs and limits input to 65,536 bytes. These small structured mutations exercise acceptance properties and can run without a network or a signing identity.

## Replay and handling

Use `pwsh -NoProfile -NonInteractive -File ./tools/Test-Windows.ps1` on a provisioned Windows host. For focused replay after a build, run `dotnet test tests/Unda22.Core.Tests -c Release --filter FullyQualifiedName~Update` and `Invoke-Pester ./tests/PackageBytes.Tests.ps1`. Preserve a minimized inert input, the seed, affected revision and expected rejection as a regression case. Never store a real credential or execute generated content. Treat any unsafe acceptance as a release blocker.

The [Windows job](../../.gitea/workflows/build.yaml) runs the same bounded tests only on a manual dispatch. Local pre-alpha verification is active. A required hosted merge check and longer weekly and pre-release campaigns still need evidence before Product adoption. No scheduled build has been enabled.

The maintainer reviews this assessment at least every 90 days and whenever input boundaries change. Revisit before adding external content, file import, model input or user-provided configuration. Record parser-specific invariants, campaigns and replay instructions before such a parser ships.
