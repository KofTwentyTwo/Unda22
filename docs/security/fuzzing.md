# Parser scope and regression campaigns

Reviewed 16 December 2026 for the headless harness and private study. The CLI accepts `--smoke` or `--pcm SEED SECONDS`. Tests reject missing, unknown and extra arguments, signs, overflow, zero duration, excessive duration and fractional input. The C boundary receives a version, an opaque handle, a seed, a sample buffer and counts. Contract tests cover nulls, maximum frame counts, short buffers and ownership. The native runtime parses no user content. The developer export tool supplies generated PCM and the resulting FLAC to local FFmpeg tools.

## Release boundaries

Treat the public origin and downloaded metadata as untrusted. The [update tests](../../tests/Unda22.Core.Tests/UpdateFeedTests.cs) use an anonymous in-memory HTTP handler and a fresh directory. Seed 22 inserts ten different strings into each attachment name in the stable fixture. All 180 altered names must fail before the first attachment request. A second pass changes each of the 17 checksum records in turn and recomputes the manifest length and digest. Each of those 170 cases must fail after reading only the release page and manifest. The manifest omits its own hash. Both passes follow the fixture as the inventory grows.

Other cases cover duplicate IDs, changed revisions, wrong channels, noncanonical versions, stale manifests, oversized metadata, interrupted writes and retry. Check the 1 MiB page, 1,000 record, 4 KiB checksum and 512 MiB per-asset bounds when changing the format. No staged bytes are executed.

The [archive tests](../../tests/PackageBytes.Tests.ps1) generate entries with seed 22 and eight path or alias prefixes. Require rejection before extraction. Other cases replace all three metadata copies together, insert duplicate fields, omit the license, change dependency bytes or remove a required file. The XML gate prohibits DTDs and limits input to 65,536 bytes. These small structured mutations exercise acceptance properties and can run without a network or a signing identity.

## Replay and handling

Run the [parser checks](../../tools/Test-UpdateParsers.ps1) from the repository root with the SDK in `global.json` and PowerShell 7.4 or later.

```powershell
pwsh -NoProfile -NonInteractive -File ./tools/Test-UpdateParsers.ps1 -FetchPester
```

Omit `-FetchPester` to use an installed Pester 5.7.1. The script restores locked packages into a fresh build and runs the feed and archive suites without the native player. It requires both mutation variants and the generated archive case. Preserve a minimized inert input, the seed, affected revision and expected rejection as a regression case. Never store a real credential or execute generated content. Treat any unsafe acceptance as a release blocker.

The [branch workflow](../../.gitea/workflows/checks.yaml) runs `parsers` on branch pushes including main. The protected `checks / gates` job depends on it. The publisher also checks the parser result on that same main revision and attempt. The [manual Windows job](../../.gitea/workflows/build.yaml) runs the suites through the full Windows test harness. Longer weekly and pre-release campaigns remain open under [issue 22](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22).

The maintainer reviews this assessment at least every 90 days and whenever input boundaries change. Revisit before adding external content, file import, model input or user-provided configuration. Record parser-specific invariants, campaigns and replay instructions before such a parser ships.
