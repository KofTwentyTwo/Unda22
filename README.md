# Unda22

**An endless, original progressive-house performance for deep work.** Press Play, go back to the editor and let a few notes grow into a melody. Open a second screen when you want to see the music move across a dark lake.

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Milestones](https://git.kof22.com/KofTwentyTwo/Unda22/milestones) · [Issue index](docs/Issue-index.md) · [Roadmap](docs/Unda22-roadmap.md) · [Product design](docs/Unda22-design.md)

**Tier** | Internal. This private Windows project targets [KofTwentyTwo standards v1.2.1](https://git.kof22.com/KofTwentyTwo/standards/src/tag/v1.2.1) and uses the [C and C++ profile](https://git.kof22.com/KofTwentyTwo/standards/src/commit/8e0520652d401652f3b1a42ed8bddedb9c086762/standards/coding/cpp.md). [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md) · [License](LICENSE)

## Install the build tools

The native engine renders Blue Hour offline and the Windows adapter plays the same performance through shared WASAPI. A Windows 11 x64 desktop player is available from source. The signed installer is still in development. See the [Windows player guide](docs/Windows-player.md) for the controls, display options and recovery steps.

- Use Windows 11 x64 and Visual Studio 2026 or Build Tools with the MSVC v145 x64 toolset **14.52.37025**, Windows SDK **10.0.26100.0** and the bundled LLVM x64 tools (clang-format and clang-tidy, tested with **22.1.3**).
- Install [Kitware CMake 4.2.3 for Windows x64](https://github.com/Kitware/CMake/releases/download/v4.2.3/cmake-4.2.3-windows-x86_64.zip). Verify the ZIP with `Get-FileHash -Algorithm SHA256` against the [upstream manifest](https://github.com/Kitware/CMake/releases/download/v4.2.3/cmake-4.2.3-SHA-256.txt). The expected digest is `eb4ebf5155dbb05436d675706b2a08189430df58904257ae5e91bcba4c86933c`. Extract it and put its `bin` directory on your session PATH.
- The native targets use C17, C++20 and the static MSVC runtime. There are no third-party runtime libraries or packages to restore.

## Build from source

From PowerShell, with Git access to the private repository, run

```powershell
git clone https://git.kof22.com/KofTwentyTwo/Unda22.git
Set-Location Unda22
cmake --workflow --preset windows-x64
```

The preset configures, builds Release, runs the contract and CLI tests, checks formatting and runs static analysis. Everything runs locally. For the quick edit cycle after that first build, use PowerShell 7 and run

```powershell
cmake --build --preset windows-x64 && ctest --preset windows-x64 -L fast
```

The fast set exercises the DLL and CLI. The full workflow also checks formatting and static analysis. Use `ctest --preset windows-x64 --verbose` to inspect individual results.

## Build and test the Windows player

Build the native Release preset first. Install the .NET 10 SDK (tested with 10.0.403), the Windows App SDK C# build tools and PowerShell 7.4 or newer. The .NET restore uses the pinned NuGet packages and lock files. Allow the first restore to access NuGet. Run the [managed and window checks](docs/adr/0003-windows-player.md) from the repository root.

```powershell
./tools/Test-Desktop.ps1 -Format -Desktop
./src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.exe
```

To reproduce the manual alpha job locally, run `pwsh -NoProfile -NonInteractive -File ./tools/Invoke-Alpha.ps1`. This [rehearsal](docs/Windows-verification.md#choose-a-test-host) downloads verified temporary build tools, runs the headless checks and leaves the hosted runner idle.

For the [Windows acceptance suite](docs/Windows-verification.md), run `./tools/Test-Windows.ps1`. Add `-Desktop -Hardware -Package -Candidate` on an interactive workstation to exercise the physical adapter, muted playback, full master and packaged player. Keep eight-hour and 24-hour tests on a dedicated host.

For a local check while the player is running, use `./tools/Test-Desktop.ps1 -Offscreen -Format`. It runs the private WinUI fixtures in a signed-in Windows session with a hardware GPU. It captures only the fixture's window. For the quick local pass, omit all switches. The default builds the self-contained application and verifies the handwritten Core coverage gate. The desktop option needs an interactive session with no existing player. It exercises the real WinUI controls in isolated profiles. Keep the entire Release directory together, including both native libraries.

The player opens paused. Use Tab to reach Play, Mute and Volume. Space activates a focused button. The arrow keys adjust a focused slider. The Windows mix appears after activation. Check your destination before pressing Play after a device change. No account, music service or model is required.

Stay here settles into the current groove at a phrase boundary. Move on asks for a related answer. Use Visuals to switch between Blue Hour, Hi-Fi Spectrum and Stereo VU. Show in places the visual inside the player or on a full screen. Press Escape to return. Closing the player hides it in the notification area. Reopen from the tray or by launching the player again. Use Quit or Ctrl+Q to end playback.

## How to use the harness

```powershell
.\out\windows-x64\Release\unda22.exe --smoke
```

Keep `unda22_engine.dll` beside the executable. A successful check returns zero and a JSON object with `"passed":true`. The probe renders 257 stereo frames into memory, resets the engine and compares the second render. It produces no audible sound and opens no audio endpoint, window, network connection or model. See the [native interface decision](docs/adr/0001-native-engine.md) for the contract.

## Test Windows playback

The regular preset exercises simulated headphone removal, a missing device, repeated failures, explicit retry, volume ramps, empty queues, wraparound and source identity. It opens no audio device. The [Windows adapter](docs/adr/0002-windows-audio.md) has a separate hardware suite. It submits silent packets through the current multimedia endpoint at zero gain. It leaves system volume and routing unchanged.

```powershell
ctest --preset windows-x64 -R '^playback\.'
ctest --preset windows-audio --output-junit endpoint.xml
```

The opt-in run exercises both native sources at 48 and 96 kHz. It reports the negotiated Windows mix, time to first submission, pause drain, process CPU, fill level, underruns and late renders. It fails on missing audio, a stalled transport, underruns or unsafe recovery. Set the environment variable `UNDA22_TEST_MIX_RATE` to `44100`, `48000` or `96000` to require that mix on a lab machine. A device mismatch fails the test. Leave it unset to accept any negotiated rate.

## Test the listening reference

Use the [render prerequisites](#render-a-listening-study) and Pester 5.7.1. The fast native suite checks partition independence across seeds and phrase boundaries. The study suite tests a real eight-second FLAC, one-sample drift, clipping, truncation, corrupt audio and export failures. The candidate suite renders the full 30 minutes. Both are opt-in.

```powershell
ctest --preset windows-study
ctest --preset windows-candidate
```

Both suites retain the render, build hashes, tool versions and measurements under `out/regression`. If the check fails, start with `stage` and `failure` in `measurements.json`. Inspect the opening, arrival, late passage and full performance. The [v2 reference](tests/references/blue-hour-v2.json) fixes sample identity for the pinned Release build. Meter readings allow 0.5 LU and 0.5 dB of variation. True peak must remain at or below −1 dBTP. To review an existing candidate, use `./tools/Test-BlueHour.ps1 -Full -Path <file.flac>`.

A changed digest requires investigation. To adopt an intentional musical change, increment the content version, keep the prior fixture, compare both renders at matched volume and link the listening explanation, audio and measurements in the ticket and PR. Never regenerate the expected values automatically on failure.

## Render a listening study

Use PowerShell 7.4 or newer and trusted local `ffmpeg.exe` and `ffprobe.exe` tools on PATH. The reference run used FFmpeg 9.1. Encoding and analysis are developer tools. They are outside the playback engine. Allow about 1.1 GB of free space for the 30-minute export.

```powershell
./tools/Export-BlueHour.ps1 -Seed 22 -Seconds 1800 -OutputPath ./out/Blue-Hour.flac
```

Choose an existing directory and an unused file name. The [export script](tools/Export-BlueHour.ps1) runs the native CLI, checks the decoded 24-bit, 48 kHz stereo PCM against the packed source and writes an adjacent JSON manifest. It records the seed, engine and content revisions, frame count, hashes, loudness and true peak. The full session has 86,400,000 frames. Keep the FLAC and JSON together outside Git.

The native command `unda22.exe --pcm SEED SECONDS` sends signed little-endian stereo samples to a binary stream. Use an unsigned 64-bit decimal seed and 1–86,400 whole seconds. The excerpt ends at the requested frame without changing the live master or adding a fade. Press Ctrl+C to cancel an export. A normal cancellation removes the staging files. A power loss can leave a hidden `.unda22-*` directory beside the destination.

## Development sequence

1. Start with the [annotated Blue Hour study and 12-minute score](docs/Blue-Hour.md) and the [Windows x64 headless harness](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2).
2. [Render 30 original minutes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/9) from a repeatable seed. [Listen while coding](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) before committing to the full player.
3. If the music holds up, finish live playback, the small Windows player, the optional shader and the [signed release](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

**Keep Windows builds local until an alpha test is requested.** Pushes run repository, documentation and security checks. The [Windows alpha test](.gitea/workflows/build.yaml) requires a manual start and cannot publish a release. [Issue 11](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) tracks the alpha trial. The [Windows delivery plan](docs/Windows-delivery.md) covers later builds, signing and releases.

## Release boundary

**1.0 · Press Play** is the only active scope. Windows 11 x64, one sound, one scene and one window. Playback works offline with the visuals off and no model installed. Each subsequent milestone is an independent decision after using the previous release. Other operating systems have no scheduled version.

## Original studies

| Reference | What to use it for |
| --- | --- |
| [24-bit FLAC](docs/aphelion-blue-hour-24bit.flac) · [320 kbps MP3](docs/aphelion-blue-hour-prototype.mp3) | The same 3:12 Blue Hour sketch at 44.1 kHz. Use the lossless copy for level-matched comparisons. The production mix target is 48 kHz. |
| [Browser listening sketch](docs/aphelion-player-prototype.html) | Early synthesis and interaction experiment. The original files retain the working name Aphelion. |
| [Blue Hour shader study](docs/Unda22-shader-study.html) | Three selectable procedural keyframes. This supersedes the early canvas artwork. |

Open the HTML studies locally after cloning or downloading them. The player and shader studies are separate. Keep these reference files fixed so listening and visual reviews share the same baseline.
