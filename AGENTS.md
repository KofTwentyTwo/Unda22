# Working on Unda22

Read [CONTRIBUTING.md](CONTRIBUTING.md), [the roadmap](docs/Unda22-roadmap.md) and the current [KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards). Work on an issue branch and submit a pull request. Sign and sign off commits and include the model co-author trailer for substantial AI changes. Leave approval, merging, settings, tags and publication to the maintainer.

Follow the [Gitea issue workflow](CONTRIBUTING.md#keep-the-gitea-issue-current) throughout the work. Update the fields and comment when starting, making progress, handing off for review and completing a ticket. Reference the issue in every commit and link the pushed commits and verification evidence from the issue. Leave work awaiting merge open in Verification.

Keep native builds, tests and coverage local until the maintainer requests an alpha CI trial. Never dispatch the Windows build as part of an ordinary push. Use `cmake --build --preset windows-x64 && ctest --preset windows-x64 -L fast` for incremental work. Run `cmake --workflow --preset windows-x64` for a clean checkout and full verification. Run the [coverage check](CONTRIBUTING.md#native-coverage) for native changes.

Keep the C ABI documented, preserve offline operation and leave device I/O outside the engine. Use [the listening study](docs/Blue-Hour.md) when judging musical changes. Keep Windows 1.0 focused on the first listening decision.
