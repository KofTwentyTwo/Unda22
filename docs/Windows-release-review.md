# Windows 1.0 candidate review

Keep one copy per candidate on [the release issue](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31). Record the exact main revision, protected tag, Windows run URL, content version, expected publisher, SHA-256 of Setup, MSI, portable ZIP and full package, and a link to the verified release manifest. Replace pending entries with dated pass or fail evidence and defect links. A new binary invalidates the affected evidence.

## Check the release revision

Before a squash merge, compare its author and sign-off with the signed source commits. Preserve the matching `Signed-off-by` line and any co-author trailers in the final message. After the merge, verify the Forge signature and compare the merged tree with the tested tree. Check the DCO result for the new main revision before tagging.

## Signed test matrix

| Required evidence | Reference workstation | Windows 11 x64 laptop, 8 GB |
| --- | --- | --- |
| Windows build, CPU, GPU, RAM, screen, DPI, audio route and mix | Pending | Pending |
| Clean download, hashes, trusted publisher and timestamp on owned files and branded helpers | Pending | Pending |
| Standard-user install offline, paused start, intentional playback and screen off | Pending | Pending |
| Splash and About show the version, first nine Git digits and UTC publish date in the verified build record | Pending | Pending |
| Portable launcher, profile shared only within the same channel, no automatic installation | Pending | Pending |
| Keyboard and Narrator, large text, reduced motion, close, media controls, shell restart and Quit | Pending | Pending |
| Hot-unplug, USB and Bluetooth, sleep, default device change, deliberate resume | Pending | Pending |
| Chosen display, Escape, rate, occlusion, removal, unavailable graphics and restart | Pending | Pending |
| Eight-hour session under load, 24-hour resources, defects and retests | Pending | Pending |
| MSI and Setup separately, automatic check, close to tray, install on Quit without relaunch | Pending | Pending |
| Persisted opt-out, manual download, Later, approved restart and channel isolation | Pending | Pending |
| Interrupted update, retry, downgrade rejection, saved volume and placement | Pending | Pending |
| Uninstall, verify settings retention, reinstall and offline restart | Pending | Pending |

Use [the host-specific procedures](Windows-verification.md) for the automated portion. Run the [installed player test](Windows-verification.md#signed-installation) and the [reinstall test](Windows-verification.md#retain-preferences-across-removal) separately for MSI and Setup. Repeat the installed player test with the new build record after an upgrade. Record human listening outcomes separately. Keep the device log free of account names, device IDs, secrets and unrelated window content.

## Promotion and recovery

1. Confirm the release job can validate its issuer and trust scope. Check tag protection, resolved commit, main revision and results on that exact revision. Do not send an untrusted job any signing or publishing credentials.
2. Validate the owned binary catalog, dependency hashes, certificate chain, SHA-256 timestamps, packaged launchers, MSI and Setup payload using the pinned standards helper. Recompute the inventory and sums after all signing has finished. Verify from a fresh folder against a separately trusted checksum file.
3. Keep the release in draft until every downloaded asset matches. The local reconciliation tests cover missing, extra, changed, interrupted and already-published inventories. A retry may fill missing names in an identical draft. A published mismatch stops promotion. Preserve it for investigation.
4. Keep Dev, Nightly and stable releases on their own feeds. Keep portable upgrades manual. The installed player must continue offline if the feed is unavailable. Never distribute a maintainer credential.
5. On a bad update, halt new promotion, retain the incident hashes and identify the last verified compatible release. Close the player and back up that channel's settings before any reinstall. Use the verified offline installer in an isolated account or issue a higher fixed version through the same checks. Keep production data intact. Recheck offline playback and settings before resuming promotion.

[Alpha 6](https://git.kof22.com/KofTwentyTwo/Unda22/actions/runs/9537), [Alpha 7](https://git.kof22.com/KofTwentyTwo/Unda22/actions/runs/9736) and [Nightly 20261218](https://git.kof22.com/KofTwentyTwo/Unda22/actions/runs/9545) exercised production signing and publication. The signed installation and upgrade matrix above still needs evidence for each candidate.

## Public update verification

After publishing a stable build, compare the version on the [download page](https://unda22.com/download) and in the [README](../README.md) with the latest stable Gitea release. Update the README version, three package links, checksum link and release notes together. From the public README, download all three files without signing in and compare their SHA-256 hashes with both the website list and the tagged release manifest. Record the results on the release ticket.

For each channel, run the [public handoff checks](Windows-verification.md#published-update-handoff) with the verified download. Keep the client and package hashes with the results. With an earlier signed client, run the [isolated update and recovery check](Windows-verification.md#isolated-update-and-recovery) to test file replacement and settings compatibility. Record the following installed upgrade exercises separately.

Start with an earlier signed build that supports the current update format on the same channel. Alpha 4 requires a manual upgrade. Use separate clean profiles for MSI and Setup on each machine. Record both release IDs, hashes, channel, publisher, installed version, volume and window bounds. Confirm offline playback before and after each test.

Before the first relaunch after an automatic update on Quit, run the read-only [MSI check](Windows-verification.md#verify-an-appkit-update-on-a-fresh-msi-installation) or [Setup check](Windows-verification.md#verify-an-appkit-update-on-a-fresh-setup-installation). Windows can display the same numeric version for two different previews.

| Exercise | Expected result |
| --- | --- |
| Launch an eligible signed installation with fresh settings | The player checks its own channel once, anonymously. A newer package downloads and verifies in the background. Playback and the installed version stay unchanged. |
| Close to the tray once the update is ready | Music keeps playing. The helper stays idle. Choose **Quit** and confirm one installation with no relaunch. Open the app yourself and verify version, signature, volume and bounds. |
| Select **Install now** after a background download | Confirm the version and choose **Later**. Playback and the ready indicator stay active. Open the dialog again and approve restart. Expect one installer download in total, a final verification and exactly one restart. Verify version and settings. |
| Turn automatic checks off while an update is ready | The pending download is discarded. Quit and reopen. Confirm the original version and no automatic feed request. Enable checks again and verify the preference on the next launch. |
| Check manually while automatic checks are off | Download requires approval. **Later** drops the temporary package. Check again, approve download and choose **Restart and install**. Confirm one restart with settings preserved and automatic checks still off. |
| Cancel a transfer or go offline before Quit | The player leaves no partial download, applies nothing and remains usable offline. Retry online and verify the installed version after the next handoff. |
| Simulate a conflicting package in the isolated update tests | The check reads the release list and manifest, skips the installer transfer and logs recovery guidance. A manual check shows **Update needs a manual install**. Introduce the conflict during restart approval and verify that the helper never launches. Restore the verified bytes and confirm a retry requires fresh approval. |
| Try a different channel, portable copy or unsigned build | Other channels keep their own versions and settings. Portable and unsigned builds perform no installed update checks. |

Inspect **Activity log** and **Errors only**. A network outage produces a warning. User cancellation and deferral are informational. A rejected package, changed publisher or failed updater launch produces an error with no paths, exception text or credentials. The [installed update tests](../tests/Unda22.Core.Tests/InstalledUpdatesTests.cs) rehearse withdrawal, corruption and failed launches against an isolated feed. Leave published releases intact.

[Discovery](../src/Unda22.Core/InstalledUpdates.cs) checks local identity and cached Windows trust. The [client](../src/Unda22.Core/UpdateFeed.cs) sends no credentials or cookies and follows no redirects. Verify that it selects the highest eligible version and rechecks the offer before downloading and before installation. Check the manifest digest, Setup publisher, embedded package and local helper. A changed offer or conflicting local package stops the update. An existing verified package may be reused after a failed handoff. A successful handoff alone cannot establish that the installed version changed.

### Update version checks

Run the [feed tests](../tests/Unda22.Core.Tests/UpdateFeedTests.cs) and [installer tests](../tests/WindowsPackage.Tests.ps1) when changing the release scheme. Both read the [same version examples](../tests/references/windows-versions.json). Add boundary examples for any new version format. The installed version and the offer must use a supported format for the same channel. The offer must advance both the semantic version and the Windows Installer version.

For Nightly, Windows compares the major and minor version followed by the number of days since 2000-01-01 UTC. Within the same major and minor version, a higher patch with an unchanged or earlier day cannot upgrade the MSI. Test the year boundary and leap days. For numbered previews, keep the earlier `.0.N` releases before `.N` in each alpha, beta and rc series.

An unsupported tag must leave the highest eligible release visible. Once an eligible release is selected, a failed inventory, checksum or publisher check must stop the update. Never silently choose a lower release after a verification failure.

## Gitea publisher contract

Keep the publisher disconnected from the manual Windows alpha workflow. Before creating a candidate tag, check a specific reviewed commit using a SecureString supplied by the caller. This reads Gitea and requires no package, tag or write request.

```powershell
Import-Module ./tools/GiteaRelease.psm1
Get-UndaReleasePolicy -Token $readToken -Revision (git rev-parse origin/main)
```

Check the returned revision and workflow run IDs. Gitea must verify the commit signature and report a public repository with the `main` rule in effect. The credential must have no direct push access to that branch. The only tag rule must cover `v*` and name only the maintainer in CODEOWNERS. Revisit this policy when changing maintainers or rules.

After approval, the stable tag must point directly to the reviewed commit and carry the maintainer's SSH signature. For `v1.0.0`, the entire tag message is `Unda22 v1.0.0 on protected main`. Check the annotated tag against [the pinned signer](../tools/release-signers) before pushing. The workflow independently verifies the tag before signing and again before publication, even when Gitea returns the protection rules. If verification fails after upload, keep the draft private.

| Main push workflow | Required successful jobs |
| --- | --- |
| checks.yaml | gates, docs, lint, dco, assurance, binaries, conventional-commits |
| security.yaml | security, workflows, malware, secrets, sca |

The publisher requires these twelve checks and verifies any additional required status. For each job in the table, it parses the local run and job IDs from the status, reads the current workflow attempt from the fixed Gitea origin and matches its event, ref, job name, result and commit. It also requires the [parser tests](security/fuzzing.md) and source quality checks in the same `checks.yaml` attempt as `gates`, and a successful `codeql` job in the matching `security.yaml` attempt. A missing context, incomplete list, duplicate result, stale attempt or changed job stops publication. Review the mapping after workflow or server changes.

Enable a dedicated tag workflow only once signing and the release review are ready. Verify the following contract on the target server before enabling writes.

- The publisher repeats the policy check before staging and again before publishing. It resolves the existing tag to the exact approved main revision and refuses to create missing tags.
- The release workflow is `release.yaml` on a tag push. Its current Gitea attempt must report exactly one successful job each named `build`, `verify` and `signing` on that revision. Check the server's actual workflow path, names and token scopes during the trusted trial. No ordinary push job needs a publishing credential.
- Use a dedicated Windows publication host per channel. A named mutex prevents concurrent writers on that host. If several runners can publish the same channel, configure a single queue across runners before enabling them. The mutex cannot serialize different hosts.
- Transfer the stage, evidence, signing receipts and artifacts together in a private distribution archive. Run the [signing steps](#windows-signing-steps) on a clean tag checkout. The build record includes the tag commit, UTC package publish date, Gitea run ID, tool versions and final native hashes. It carries no independent cryptographic attestation.
- Complete the signature checks, then supply the trusted publisher subject and a short-lived, job-scoped token to `Publish-UndaRelease`. Pass the token in memory as a SecureString. Do not put a literal token in commands, package metadata or the player.

Pass the trusted job’s `github.run_attempt` context to both signing and publication as `UNDA22_WORKFLOW_ATTEMPT`. [Gitea’s workflow context](https://github.com/go-gitea/gitea/blob/main/services/actions/context.go) assigns a new attempt number on retry while retaining the run ID. Use the value supplied to the job at startup. Reading the latest attempt to populate this parameter could let a superseded job continue.

Both entry points require the same tag push, revision, run ID and active attempt after checking the prerequisite jobs. Publication repeats the attempt check before creating a draft, before each upload and after rechecking policy before publication. A new attempt must pass its own job checks. It may resume missing files from the identical distribution on the same run.

Have the runner terminate the process on cancellation. [Gitea can report a cancelling run as in progress](https://github.com/go-gitea/gitea/blob/main/services/convert/action.go). A read and the subsequent write are separate requests. A stopped run can leave a partial draft for the next attempt to verify.

The trusted job calls the module from the repository root with its staged build and job configuration.

```powershell
Import-Module ./tools/GiteaRelease.psm1
$inputs = @{
   Run             = $stagingRoot
   Ref             = $env:GITHUB_REF
   Revision        = $env:GITHUB_SHA
   WorkflowRun     = [long]$env:GITHUB_RUN_ID
   WorkflowAttempt = [long]$env:UNDA22_WORKFLOW_ATTEMPT
   Token           = $releaseToken
   ExpectedSubject = $publisher
   Trust           = @{
      Builder   = $sharedWorkflowPermalink
      PublicKey = $protectedPublicKeyPath
      KeyHash   = $protectedPublicKeySHA256
   }
}
Publish-UndaRelease @inputs -WhatIf
```

The read-only invocation checks Gitea authorization conditions and stops before touching local inventory or writing to Gitea. A trusted invocation without `-WhatIf` verifies the signed package, creates or checks an exact `SHA256SUMS` and identifies the draft by its version, revision, notes and digest. It uploads missing names, downloads each attachment by UUID from the fixed Gitea host, checks the refs and jobs again, and publishes only a complete matching draft. It rejects empty assets, files over 512 MiB and checksum lists over 4 KiB before creating a draft. The module never deletes or overwrites a release file.

Gitea can return partial tag matches. For example, a search for `v1.0.0` can also return `v1.0.0-alpha.0.1`. The publisher checks every page of published and draft results and selects only the exact, case-sensitive tag. A changing total, repeated ID, incorrect draft status or duplicate exact match stops the operation. A published result must have the publication time expected by the Windows update reader.

After publication and on every retry of a published tag, the publisher checks the same anonymous listing the Windows player reads. It compares the release ID, revision, title, notes, channel, publication time and complete attachment inventory with the authenticated record. It downloads every attachment by UUID without credentials or redirects, requires HTTP 200 and checks the bytes against the sealed hashes. The public feed must fit the player's limits of 1,000 releases, 20 entries per page and 1 MiB per page.

A failed public check means the release may already be visible. Stop distribution, check anonymous access and preserve the original evidence. Retry the same run after restoring access. Verification of an existing published release performs no edits or uploads.

If an upload is interrupted, preserve the original staged files and retry the same run. A changed file, unknown name, conflicting release or failed check stops publication. After a published mismatch, halt promotion, preserve evidence and follow the recovery procedure above. The [protocol tests](../tests/Publication.Tests.ps1) intercept the HTTP client and substitute local fixture files for the signed set. The separate [signature checks](../tools/Test-SignedPackage.ps1) require real binaries and a trusted subject.

## Windows signing steps

The local rehearsal runs the [same transfer code](../tools/WindowsTransfer.psm1) in separate folders and records the two archive digests in `transfer.json`. The [transfer tests](../tests/Transfer.Tests.ps1) exercise altered binaries, job identity, filename collisions and checkout changes.

### Private Windows exchange

The [hosted workflow](../.gitea/workflows/release.yaml) calls [Invoke-Release.ps1](../tools/Invoke-Release.ps1) through the shared Windows workflow. The standard Windows runner uses a private profile directory for each run and attempt across stable, Dev and Nightly. The four jobs use clean checkouts. Each receiving job verifies the transfer against the digest from Gitea.

For jobs on different hosts, configure the optional private exchange.

1. Provision a dedicated private SMB share. Limit access to the protected jobs for this repository and attempt. Use short-lived Windows identities and restrict network access to the expected server. Keep ordinary repository readers, pull requests, other runs and anonymous clients out. Provide create, read, rename and delete rights only where each job needs them. Keep signing credentials off the share.
2. Set the machine environment variable `UNDA22_TRANSFER_SHARE` to the same direct share on each host, for example `\\files.example.test\Unda22$`. Use the fully qualified DNS name without a trailing slash. Workflow inputs and process variables cannot select the destination.
3. In Windows Group Policy, configure **Network Provider → Hardened UNC Paths** for that exact path with `RequireMutualAuthentication=1,RequireIntegrity=1,RequirePrivacy=1`. Verify the effective [SMB protections](https://learn.microsoft.com/en-us/windows-server/storage/file-server/smb-interception-defense) on the client and server. A malformed setting, absent rule or unavailable share stops the job. Check each job log for the private share selection.
4. Configure storage cleanup on completion, failure and cancellation. The build alone creates the `<run>-<attempt>` directory. Each copy uses a temporary file and a SHA-256 check before exposing the final name. The signer removes the shared application ZIP once the distribution is available. The publisher removes the distribution ZIP upon success. Purge abandoned files and directories independently of the jobs.

Repeat the handoff with private storage scoped to the run and attempt, then verify the next job rejects missing files, other attempts and altered bytes. The [local exchange tests](../tests/WindowsExchange.Tests.ps1) exercise policy and file handling without connecting to a server.

Each job starts with the same protected tag checked out cleanly. Import `./tools/WindowsTransfer.psm1` in each PowerShell session. Use private storage scoped to the run and attempt and fresh local directories. In the examples, `$attempt` comes from the job's `UNDA22_WORKFLOW_ATTEMPT` after `Get-UndaTransferIdentity` verifies it against the active Gitea run, revision and tag. Both ZIP catalogs must match that attempt before extraction. Pass each digest through a trusted job output independently of the ZIP. Never take an expected hash from a downloaded file. Neither ZIP is a public release asset.

### Build and verification

Build the Release native targets first. Use the pinned signing verifier from standards. The build job checks the published DLLs against the native build, records the smoke result and exports one self-contained application.

```powershell
$build = ./tools/New-PackageStage.ps1 -Tag $tag -Gitea -WorkflowAttempt $attempt -SigningModule $verifier
$buildDigest = Export-UndaTransfer -Run $build.Run -StageHash $build.StageHash -Tag $tag -Archive $appZip -Gitea -WorkflowAttempt $attempt
```

The verification job requires an interactive Windows desktop and the [Windows test tools](Windows-verification.md#choose-a-test-host). Keep the signing identity off this host. The verifier imports the original ZIP, runs the source gates and launches the transferred player with an isolated profile. It checks the desktop results against the six shipped binaries and repeats the Core and software graphics suites in private test folders with the transferred DLLs. Check the [loaded library evidence](Windows-verification.md#portable-rehearsal) in `tests/Core.trx` and `tests/Graphics.trx` against the imported application. The 30-minute render uses the imported engine DLL beside a separate test CLI. The verifier compares the audio report with the staged engine and content, then checks the checkout, local stage and archive again.

```powershell
$verifiedDigest = Test-UndaTransfer -Archive $appZip -Digest $buildDigest -Tag $tag -Destination $verifyFolder -Gitea -WorkflowAttempt $attempt
```

Only forward the returned digest after the verification job succeeds. Keep the original ZIP for signing. Retain the desktop TRX, coverage, audio measurements and build logs with the job. The separate hardware, listening and signed installation checks remain part of candidate approval.

### Signing and publication

The shared signing job downloads the original build artifact and verifies it against the digest from verification. The import reconstructs absolute paths for this workspace and returns the digest of that local stage. Provision Velopack CLI 1.2.161 under `out/tools`, the pinned standards verifier and the locked NuGet cache for license collection. Restore the tagged dependency graph into a fresh `.build` directory beside the imported stage. Keep signing credentials outside the restore environment. The inventory requires a locked Windows x64 graph with matching player, Core and Graphics versions. Reuse the verified application binaries.

The shared signer accepts a single absolute `-FilePath`, signs in place with SHA-256 and a trusted timestamp, and exits nonzero on failure. Its reviewed SHA-256 and expected publisher come from protected configuration. Isolate the signing credential from the source, packager and command arguments. Use an in-memory read token for the main, tag and job checks.

```powershell
Import-Module ./tools/Delivery.psm1
$stage = Import-UndaTransfer -Archive $appZip -Digest $verifiedDigest -Tag $tag -Destination $signFolder -Gitea -WorkflowAttempt $attempt
$version = (Get-UndaRelease $tag).Version
dotnet restore Unda22.slnx --locked-mode -p:Platform=x64 "-p:Version=$version" --artifacts-path "$($stage.Run).build"
if($LASTEXITCODE) { throw 'Package restore failed.' }
$pack = @{
   Run             = $stage.Run
   StageHash       = $stage.StageHash
   Tag             = $tag
   Token           = $readToken
   WorkflowAttempt = $attempt
   Signer          = $sharedSignerPath
   SignerHash      = $reviewedSignerHash
   ExpectedSubject = $publisher
}
./tools/Complete-Package.ps1 @pack -Gitea
```

The publisher and the update reader expect 18 filenames. The twelve primary downloads are Setup, MSI, portable ZIP, full package, channel feed, four versioned [CycloneDX 1.6](https://cyclonedx.org/schema/bom-1.6.schema.json) documents, build record, listener guide and `THIRD-PARTY-NOTICES.txt`. Five Sigstore bundles accompany the files. `SHA256SUMS` covers all seventeen downloads. The publisher verifies the signatures. The player checks the attachment inventory and checksum manifest and verifies the Windows publisher before installation. It does not independently fetch or verify the five attestations.

The [attestation module](../tools/ReleaseAttestation.psm1) generates five in-toto v1 statements. The versioned `-provenance.sigstore.json` bundle signs [SLSA provenance](https://slsa.dev/spec/v1.1/provenance) covering all twelve primary downloads in ordinal filename order. The predicate records the application repository, version tag, resolved source commit, Gitea run and builder. The other bundles end in `-setup.cdx.sigstore.json`, `-msi.cdx.sigstore.json`, `-portable.cdx.sigstore.json` and `-full.cdx.sigstore.json`. Each binds one compiled download to the exact corresponding JSON inventory with predicate type `https://cyclonedx.org/bom`.

The protected shared job must resolve the actual builder permalink from its checked-out shared workflow. The accepted form is `https://git.kof22.com/KofTwentyTwo/ci-workflows/src/commit/<40 lowercase hex characters>/.gitea/workflows/<filename>.yaml`. The signer returns the SHA-256 of the raw PEM public key through a protected job output. Verify the key against that fingerprint before trusting it. Never accept an expected fingerprint, archive digest or builder selected by the downloaded archive.

After Windows signing and verification, reconstruct the statement inputs on the trusted host.

```powershell
Import-Module ./tools/Delivery.psm1
Import-Module ./tools/WindowsPackage.psm1
Import-Module ./tools/ReleaseAttestation.psm1
$product = Get-UndaRelease $tag
$primary = @(Get-UndaPayload $product "$($stage.Run)/artifacts")
$primary += @(Get-UndaEvidence $product "$($stage.Run)/evidence" $env:GITHUB_SHA)
$statementInputs = @{
   Assets      = $primary
   Release     = $product
   Revision    = $env:GITHUB_SHA
   WorkflowRun = [long]$env:GITHUB_RUN_ID
   Builder     = $sharedWorkflowPermalink
}
$statements = @(Get-UndaAttestationPlan @statementInputs)
```

The shared signer must independently check the subjects and builder against the protected run before signing. [Protect-Distribution.ps1](../tools/Protect-Distribution.ps1) uses [Cosign 3.1.6](https://github.com/sigstore/cosign/releases/tag/v3.1.6) to sign and verify all five statements before export. Only the shared job can access the signing key. Include the five named bundles and the public key in the private distribution. The publication job reconstructs all five statements, checks their exact payloads, verifies signatures with the independently pinned key and quotes the public key in the notes.

```powershell
$origin = Get-UndaPackageOrigin -Gitea -Tag $tag
$fingerprint = ./tools/Protect-Distribution.ps1 -Run $stage.Run -Origin $origin -Product $product -Builder $sharedWorkflowPermalink -Destination $stage.Run
$signedDigest = Export-UndaTransfer -Run $stage.Run -Tag $tag -Archive $signedZip -Distribution -Gitea -WorkflowAttempt $attempt
```

The rehearsal uses key-based verification offline. Public transparency logging and timestamp services for attestations are disabled. There is no transparency-log inclusion proof. Windows Authenticode timestamps remain required. The shared signing job, published key, protected run evidence and review of the fixed channel filenames against [K22-REL-03 through K22-REL-07](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/standards/releases.md#integrity-and-provenance) remain prerequisites for release.

After the signing job passes `Test-SignedPackage.ps1`, give the publication job the private distribution and its trusted digest. Only that job receives the release write token.

```powershell
$received = Import-UndaTransfer -Archive $signedZip -Digest $signedDigest -Tag $tag -Destination $publishFolder -Distribution -Gitea -WorkflowAttempt $attempt
$stagingRoot = $received.Run
$trust = @{ Builder = $sharedWorkflowPermalink; PublicKey = "$stagingRoot/key.pub"; KeyHash = $fingerprint }
```

The import restores `$stagingRoot/attestations` and `$stagingRoot/key.pub`. Pass the same trusted job outputs to `Publish-UndaRelease` above. Publication repeats the signature checks. Retry an interrupted upload with the same verified distribution within that attempt. A new workflow attempt requires a fresh build. Keep unsigned rehearsal results separate from trusted signing evidence.
