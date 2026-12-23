# Windows build and release plan

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Issue index](Issue-index.md) · [1.0 release checklist](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31)

Gitea protects main with twelve required checks. The maintainer verifies the signed main commit, the single `v*` rule and its allowlist before creating a release tag. Gitea builds and publishes through the [pinned Windows workflow](../.gitea/workflows/release.yaml). The [manual build](../.gitea/workflows/build.yaml) still runs without signing credentials. Run [desktop and hardware tests](Windows-verification.md) separately on an interactive machine.

## Release channels

| Installed copy | Release tag example | Updates |
| --- | --- | --- |
| Unda22 Nightly | `v1.0.0-nightly.20261218` | Later nightlies from `releases.nightly.json` |
| Unda22 Dev | `v1.0.0-alpha.7` | Later numbered previews from `releases.dev.json`, including beta and rc |
| Unda22 | `v1.0.0` | Later stable releases from `releases.stable.json` |

Each channel has a separate application identity, settings directory and MSI upgrade code. A new signed installation checks at startup. The player verifies the Windows publisher, release manifest and embedded package. It rechecks the offer on **Quit** before launching the updater. Closing to the tray leaves music playing. The ZIP stays portable. See the [player guide](Windows-player.md#installation-and-updates) to disable automatic updates or install manually.

## Nightly trigger

On the maintainer's Windows host, run `./tools/Invoke-Nightly.ps1 -WhatIf` to preview the next action and `./tools/Register-Nightly.ps1` to install or refresh the scheduled trigger after reviewing its source. Task Scheduler runs **Unda22 nightly release** at 03:22 local time, with catch-up for missed starts. The signed-in user needs network access and Git Credential Manager. The job verifies the Forge signature on main and the authenticated maintainer account that pushed the protected tag. The task runs at limited privilege. It keeps no credentials in the task or its files.

The initial tag lookup retries a temporary connection failure or HTTP 408, 502, 503 or 504 after two seconds and then four seconds. Authentication and certificate failures stop the lookup. The trigger never retries a push.

The trigger skips an existing tag before reading main. A skip confirms only that the tag exists. Check [Gitea Actions](https://git.kof22.com/KofTwentyTwo/Unda22/actions) and the [published releases](https://git.kof22.com/KofTwentyTwo/Unda22/releases) to confirm delivery. For a new tag the trigger reads the protected main tip, verifies the twelve checks, skips already published commits and creates at most one dated tag per UTC day. It uses a bare mirror without checking out or running application code.

Both Nightly and numbered previews check every page of the `release.yaml` workflow history before pushing a new tag. A retry on an old tag still counts as active. The trigger stops if any run is unfinished, a page repeats a run, the total changes or the listing ends early. Check [Gitea Actions](https://git.kof22.com/KofTwentyTwo/Unda22/actions) before retrying. This check cannot reserve a slot against a simultaneous start on another machine.

Refresh existing registrations once after moving from the old `%LOCALAPPDATA%\Unda22\Nightly` location. The new task keeps its verified scripts, mirror and log outside the player installation so player updates cannot remove them. Registration leaves the old files untouched.

The main lookup retries temporary connection failures and HTTP 408, 502, 503 and 504 after two and four seconds. Inspect `%LOCALAPPDATA%\KofTwentyTwo\ReleaseTools\Unda22\trigger.log` for the error category or HTTP status. The script never retries a push. If the response was lost, check the remote tag and workflow before taking action. To suspend new tags, disable the task. To recover a failed tag run, inspect its logs and rerun it only while its signed revision is current. Never move an existing release tag.

## Numbered releases

For an alpha, beta or release candidate, review the exact tag in [ReleaseChannels.json](../tools/ReleaseChannels.json) through a pull request. Include a Markdown file named for that tag, such as [the RC2 summary](releases/v1.0.0-rc.2.md). Lead with what listeners can try and how to upgrade. Group the merged changes since the previous numbered preview by type. The release job puts this summary before the player guide in both the downloadable notes and the Gitea release.

After the Forge signs the protected merge and checks pass, fetch the latest main commit into your checkout. Run `./tools/Invoke-Nightly.ps1 -Preview v1.0.0-rc.2 -WhatIf` with the reviewed tag. For a new tag, the dry run checks for an active release, verifies the remote main signature using the local commit and reads the declaration from that commit. It leaves the mirror, log and tags untouched. Existing tags and previously published nightly revisions report a skip. Only remove `-WhatIf` when ready to publish. The scheduled task never passes `-Preview`.

For RC2, run [OffersRcTwoOnlyToEarlierDev](../tests/Unda22.Core.Tests/UpdateFeedTests.cs) with the current Core library and again in a private copy of the test output using the verified Alpha 7 `Unda22.Core.dll`. Check the loaded SHA-256 in each test result against the intended library. The fixture simulates a published preview and a newer draft. Only the earlier Dev installation should fetch the preview checksum list. Verify [downloads and handoff](Windows-verification.md#published-update-handoff) separately after publication.

Gitea independently verifies the Forge signature, declared version, repository, push actor, triggering actor and run identity. The signed declaration allows one numbered preview and the dated nightly on its UTC day. A stable release still requires the maintainer's individually signed annotated tag and the 1.0 review.

## Trigger and outcome

| Event | Required outcome | Issue |
| --- | --- | --- |
| Explicit Windows alpha trial on main | Manually build the selected revision, verify the local results on the runner and collect coverage. No automatic build, signing, tag, update or publication. | [Alpha CI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) |
| Audio or composition change | Compare deterministic events, timing, decoded samples, true peak and loudness with approved fixtures. Keep a short failure excerpt and its seed. | [Audio checks](https://git.kof22.com/KofTwentyTwo/Unda22/issues/12) |
| Ready to merge | Require actual passing Gitea checks for the reviewed revision. Cover native tests, managed Core, scripts and shaders. Record hardware-only evidence separately. | [Merge checks](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22) |
| Protected prerelease tag such as `v1.0.0-beta.1` | Validate the tagged main revision, build and sign a dev candidate, verify the complete draft and publish only to dev. | [Publication](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) |
| Approved stable tag such as `v1.0.0` | Repeat required checks on the exact tagged commit, sign and verify the stable artifacts, then publish the complete Gitea release automatically. Smoke-test its downloaded bytes. | [Release decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| Failed verification, interrupted upload or duplicate run | Keep failed drafts out of the feed. Resume only a matching draft. Leave a published release intact. Rehearse recovery with a known-good package or a higher fixed version. | [Updates and recovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) |

Build, verification, signing and publication each start with a clean checkout. Configure the [private Windows exchange](Windows-release-review.md#private-windows-exchange) only when jobs use different hosts. Job outputs carry the archive digests and attestation key fingerprint. Only the protected signing step receives the Azure credential. An independent job verifies the package and the complete draft before publication. It then fetches the public attachments anonymously. If any step fails, inspect the job and the actual release state before retrying.

## What should leave the runner

1. [Package](https://git.kof22.com/KofTwentyTwo/Unda22/issues/23) a self-contained Windows x64 player. Include the Windows runtime, native dependencies, shaders and approved content. Keep the studies, tools, model weights and future-platform assets out of 1.0.
2. [Sign](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24) owned binaries and the reviewed unsigned dependencies before packing, then sign the helpers, Setup and MSI during packaging. The signing catalog uses the original SHA-256 values in `Get-UndaSigningDependencyMap` for those dependencies. Review upstream packages and licenses before updating pins. Remove a pin when the supplier starts signing the file. Preserve all other vendor bytes. Verify embedded signatures with SignTool on the entire staged payload, including metadata and resource files. Verify the expected publisher and timestamp, including the payloads inside archives. Establish a trusted Gitea release identity before granting signing access. A signing failure stops promotion.
3. [Inventory and verify](https://git.kof22.com/KofTwentyTwo/Unda22/issues/25) Setup, per-user MSI, portable ZIP, full package and channel feed. Generate separate CycloneDX 1.6 documents for Setup, the MSI, the portable ZIP and the full package. Include release notes, notices, signed provenance and attestations, and SHA256SUMS of the final bytes. Keep deltas disabled until their inventory and update checks are implemented.
4. [Publish](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) through a draft. Compare the remote inventory and hashes before exposing it to updates. The shared workflow’s simple tag uploader can replace same-name assets. Follow the [publisher contract](Windows-release-review.md#gitea-publisher-contract) and verify draft and retry behavior on a trusted release trial before connecting production writes.
5. [Rehearse recovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) on an isolated channel. Test anonymous public release discovery and verify the signed publisher before updating. Keep offline install and playback available. Apply updates only when the listener agrees to restart.

## Evidence before closing 1.0

Complete the [signed test matrix and recovery review](Windows-release-review.md) for each proposed release.

Include the candidate revision, content versions, device details, final asset hashes and links to these results in [the release issue](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

- [Listening review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28) covers three distinct hour-long sessions at matched levels and a next-morning decision.
- [Workday review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29) covers eight hours of playback under load, a 24-hour memory trace, graphics isolation and device recovery.
- [Distribution review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/30) covers both the workstation and an ordinary 8 GB Windows laptop. Exercise clean installation, portable launch, offline playback, upgrade and recovery. Repeat affected checks if the final package changes.

The source is public. Keep pre-release rehearsals local. Publish stable Windows downloads only after the signed candidate passes the release review.
