# Windows build and release plan

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Issue index](Issue-index.md) · [1.0 release checklist](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31)

**Current status.** Run the [native harness](../README.md#build-from-source) and [desktop tests](../README.md#build-and-test-the-windows-player) locally throughout pre-alpha. Gitea protects main with twelve push checks, verified signatures and up-to-date pull requests. Only the named maintainer can create release tags. Squash is the only enabled merge style. The Windows job runs only by manual dispatch. The [verification guide](Windows-verification.md) covers the local suite, a pinned unsigned dev rehearsal, dependency inventory and package verification. Trusted Gitea signing, updates and publication require separate evidence.

## First alpha trial

Keep the fast feedback loop local while developing the music. After the [30-minute listening decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10), decide explicitly whether to test an alpha candidate on Gitea. A passing listening test never starts a job by itself.

Use the same command locally and on the Windows x64 runner for [issue 2](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2). Run `./tools/Test-Windows.ps1` with the pinned toolchain. The first test needs neither a desktop session nor a sound device.

Use the [shared Gitea Windows workflow](https://git.kof22.com/KofTwentyTwo/ci-workflows/src/branch/main/.gitea/workflows/windows.yaml) and the [Windows template](https://git.kof22.com/KofTwentyTwo/windows-app-template) as starting points. Check the runner image before relying on installed tools. Defer full shell work until the [30-minute listening decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10). For the managed and UI work, compare the [Windows architecture guide](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/architecture/windows-desktop-app.md) with the [existing Windows build](https://git.kof22.com/KofTwentyTwo/MarkdownViewr.Windows/src/branch/main/.gitea/workflows/build.yaml). Confirm Gitea-specific identity and publication behavior independently.

## Trigger and outcome

| Event | Required outcome | Issue |
| --- | --- | --- |
| Explicit Windows alpha trial on main | Manually build the selected revision, verify the local results on the runner and collect coverage. No automatic build, signing, tag, update or publication. | [Alpha CI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) |
| Audio or composition change | Compare deterministic events, timing, decoded samples, true peak and loudness with approved fixtures. Keep a short failure excerpt and its seed. | [Audio checks](https://git.kof22.com/KofTwentyTwo/Unda22/issues/12) |
| Ready to merge | Require actual passing Gitea checks for the reviewed revision. Cover native tests, managed Core, scripts and shaders. Record hardware-only evidence separately. | [Merge checks](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22) |
| Protected prerelease tag such as `v1.0.0-beta.1` | Validate the tagged main revision, build and sign a dev candidate, verify the complete draft and publish only to dev. | [Publication](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) |
| Approved stable tag such as `v1.0.0` | Repeat required checks on the exact tagged commit, sign and verify the stable artifacts, then publish the complete Gitea release automatically. Smoke-test its downloaded bytes. | [Release decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| Failed verification, interrupted upload or duplicate run | Keep failed drafts out of the feed. Resume only a matching draft. Leave a published release intact. Rehearse recovery with a known-good package or a higher fixed version. | [Updates and recovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) |

These tags illustrate the intended behavior. Creating the first real tag is part of the release decision. Keep untrusted fork code off the self-hosted Windows runner. Verify that each new required check exists before using its name in branch protection. Follow [K22-CI-16](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/standards/ci-cd.md) for signing. Use federation where supported. On Gitea only the shared release job on protected version tags may consume an organization signing secret. The current shared Windows build does not provide that job.

## What should leave the runner

1. [Package](https://git.kof22.com/KofTwentyTwo/Unda22/issues/23) a self-contained Windows x64 player. Include the Windows runtime, native dependencies, shaders and approved content. Keep the studies, tools, model weights and future-platform assets out of 1.0.
2. [Sign](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24) owned binaries before packing and sign Setup after packing. Verify the expected publisher and timestamp, including the payloads inside archives. Establish a trusted Gitea release identity before granting signing access. A signing failure stops promotion.
3. [Inventory and verify](https://git.kof22.com/KofTwentyTwo/Unda22/issues/25) Setup, portable ZIP, full package, channel feed and any same-channel delta. Generate separate CycloneDX 1.6 documents for Setup, the portable ZIP and the full package. Include release notes, notices, signed provenance and attestations, and SHA256SUMS of the final bytes. Keep deltas disabled until their inventory and update checks are implemented.
4. [Publish](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) through a draft. Compare the remote inventory and hashes before exposing it to updates. The shared workflow’s simple tag uploader can replace same-name assets. Follow the [publisher contract](Windows-release-review.md#gitea-publisher-contract) and verify draft and retry behavior on a trusted release trial before connecting production writes.
5. [Rehearse recovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) on an isolated channel. Test access to a private feed without embedding a maintainer credential. Keep offline install and playback available. Apply updates only when the listener agrees to restart.

## Evidence before closing 1.0

Complete the [signed test matrix and recovery review](Windows-release-review.md) for each proposed release.

Include the candidate revision, content versions, device details, final asset hashes and links to these results in [the release issue](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

- [Listening review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28) covers three distinct hour-long sessions at matched levels and a next-morning decision.
- [Workday review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29) covers eight hours of playback under load, a 24-hour memory trace, graphics isolation and device recovery.
- [Distribution review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/30) covers both the workstation and an ordinary 8 GB Windows laptop. Exercise clean installation, portable launch, offline playback, upgrade and recovery. Repeat affected checks if the final package changes.

Keep the release private while distribution is undecided. Publishing to the repository and making the repository public are separate decisions.
