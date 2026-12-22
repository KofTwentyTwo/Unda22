# Contributing to Unda22

Track work on the [Gitea board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3). Start each change from current `main` on a short-lived branch such as `feat/2-native-harness`. Link the issue, agree on observable acceptance criteria and keep changes scoped to that work. Follow the [shared standards](https://git.kof22.com/KofTwentyTwo/standards) and [security reporting process](SECURITY.md).

## Keep the Gitea issue current

1. **Start.** Confirm the scope, acceptance criteria, verification steps, owner, milestone, labels, project, branch and dependencies. Update any that changed. Record dates, estimates and time only when known. Move the card to **In progress** and comment with the first step and any blockers.
2. **During work.** Include `Refs #2` in each commit body, substituting the relevant issue number. After each meaningful change or batch of pushes, comment on the issue with the result, links to each commit and its purpose, decisions, blockers and next step. Check off criteria as evidence becomes available. Keep partial work open.
3. **Review.** Move the card to **Verification**. Link the PR, tested revision, local commands, results, relevant artifacts and remaining risks in a comment. Use `Closes #2` in the PR only for issues it fully resolves. Use `Refs` for partial contributions. Update the evidence when the revision changes.
4. **Complete.** After merge and acceptance, post a final comment linking the delivered commit and PR, verification results and any separately tracked follow-ups. Confirm the issue is closed and the card is in **Done**. Recheck dependent tickets and move eligible work to **Ready**. If Gitea closes the issue automatically, still post the completion comment and verify the board.

Read back the issue and board after updates. Preserve existing contributors' notes and attachments. Keep private project details out of public issues.

## Before review

1. Follow the [Windows toolchain and build instructions](BUILDING.md#install-the-build-tools). Run `cmake --workflow --preset windows-x64`. Address every compiler, formatter and analyzer finding. The native checks use the shared [LLVM configurations](https://git.kof22.com/KofTwentyTwo/standards/src/commit/b19c9db9ade774c92dbebf030748c2c7f6e15b62/configs/cpp) from [standards PR 63](https://git.kof22.com/KofTwentyTwo/standards/pulls/63). Keep both files in sync when updating the baseline.
2. Test changed behavior, failure paths and boundaries. Keep tests repeatable without devices or network access. For DSP changes record sample rate, seed, render version, measurements and any listening notes relevant to the issue.
3. Keep the README and architecture decisions current. Review dependency origin, license, versions and checksums. Keep generated output outside Git. Run `git diff --check` and scan with `gitleaks git . --redact`.
4. Use Conventional Commits, sign commits and include your [Developer Certificate of Origin](https://developercertificate.org/) sign-off with `git commit -S -s`. Disclose substantial AI assistance in a model-specific co-author trailer and the pull request.
5. Open a pull request to `main` with the issue, rationale, evidence and remaining risks. A maintainer reviews the code, resolves all discussions and squash-merges after the checks pass. Agents leave merge, release and repository settings to the maintainer.

## Quality checks

Run `./tools/Test-SourceQuality.ps1` before review. The same command runs in the [push workflow](.gitea/workflows/checks.yaml) and as `quality.source` in the fast CTest set, which is part of the [Windows suite](tools/Test-Windows.ps1). It checks handwritten sources under `include`, `src`, `tests` and `tools`. Use XML summaries or inherited documentation on C# members, comments above local functions, Kingsrook banners for native definitions and exports, and comment-based help for PowerShell functions. Separate C# members with three blank lines. Reference the tracking issue in work markers such as `TODO(#36)`. Review the accuracy of explanations, naming, responsibility boundaries and error paths by hand. The native header check recognizes this project's Allman layout and complements compiler and LLVM checks.

Reproduce the remaining portable checks with `pwsh -NoProfile -NonInteractive -File ./tools/Test-UpdateParsers.ps1 -FetchPester`. This verifies pinned tool downloads, analyzes scripts and runs the quality, playback mode, feed and archive tests. The [security workflow](.gitea/workflows/security.yaml) runs CodeQL for C/C++ and C# on branch pushes and weekly. Incomplete extraction or high and critical results fail the job. Review retained SARIF with `./tools/Test-CodeQL.ps1 -Directory <report-folder>`. Before publication the release verifier checks both prerequisite jobs against the actual main revision and workflow attempts.

Run Windows builds and tests locally and attach results to the pull request. Start the Windows job manually only when the maintainer requests an alpha test. Keep the engine and CLI at 100% line coverage and the change at 80% or higher. The Windows job measures the engine and CLI separately. Diff coverage and required forge checks remain part of [issue 22](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22).

## Native coverage

Use the Visual Studio Code Coverage Console on Windows with the configured build tree. The Debug build keeps source lines visible that an optimized build can inline. Adjust the Visual Studio edition in the path if needed.

```powershell
cmake --build --preset windows-x64 --config Debug
$coverage = "$env:ProgramFiles\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\Microsoft\CodeCoverage.Console\Microsoft.CodeCoverage.Console.exe"
& $coverage collect -f cobertura -o out/windows-x64/coverage.xml ctest --preset windows-x64 -C Debug -R '^(cli|engine|playback)'
```

Run `Import-Module ./tools/Delivery.psm1 -Force` and `Assert-UndaNativeCoverage -Report out/windows-x64/coverage.xml` to check the engine and CLI separately. Merge hit counts for identical file and line pairs across modules. Inline code can appear in both the DLL and the fixture executable. A tool or system header in the report does not establish coverage of application code.

`cli.faults` compiles the same C host against a test implementation of the engine API. It verifies a valid control, render and reset failures, partial and nonfinite output, replay mismatch, silence and a missing stereo channel. The production executable must reject PCM output to a Windows character device. The test executable is never distributed.

Run `Invoke-Pester -Path tests/Export-BlueHour.Tests.ps1` with Pester 5 and the [export prerequisites](BUILDING.md#render-a-listening-study) to exercise the real encoder, cancellation, write errors and existing file protection. For stem comparisons, run the Release `music_tests.exe --capture` in an empty output directory. It writes 48 kHz interleaved float files. Each frame of `rhythm.f32` contains kick, bass and stereo drums. The two stereo pairs in `voices.f32` are pad and melody. Those in `arrival.f32` are the dry mix and the master from the same 16-second performance.
