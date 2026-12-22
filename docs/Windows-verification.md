# Windows verification

Keep the fast edit cycle in [the build guide](../BUILDING.md#build-from-source). Run the following from a clean Windows 11 x64 checkout in PowerShell 7.4 or later. Install the native and managed toolchains in the guide, including the Windows SDK x64 shader compiler. Provide Pester 5.7.1, PSScriptAnalyzer 1.25.0, FFmpeg and FFprobe on the test host. Check the tool versions against the recorded candidate. Offline listening requires none of these tools.

## Choose a test host

| Command | What the run proves |
| --- | --- |
| `./tools/Test-Windows.ps1` | Native Release, C and C++ static analysis, formatting, serialized audio fixtures, PowerShell checks, Debug coverage, locked .NET restore, WinUI build, managed formatting, Core coverage and D3D11 WARP rendering. No sound device, discrete GPU or interactive desktop required. |
| `./tools/Test-Windows.ps1 -Desktop` | Adds isolated application launches, control and keyboard-focus checks, compact layout, placement across a full restart, duplicate activation, taskbar recreation, tray reopen, Quit and missing-dependency recovery. No audible playback. |
| `./tools/Test-Windows.ps1 -Hardware -Desktop` | Also opens the default endpoint muted, exercises physical recovery and short continuity, captures three hardware targets and temporarily presents full-screen visuals. The player responds to its own Windows media session. Leave other copies of Unda22 closed. |
| `./tools/Test-Windows.ps1 -Desktop -Hardware -Package -Candidate` | Adds the full 30-minute master regression, both Windows mix rates and an unsigned dev package with two independent publishes checked for identical files. Repeats launch, transport and presentation checks from an extracted portable payload. Requires access to the pinned standards module and packaging tools. |

The [manual alpha workflow](../.gitea/workflows/build.yaml) uses the [alpha launcher](../tools/Invoke-Alpha.ps1) on main only. To rehearse that job locally with the host toolchain and an empty build directory, use `pwsh -NoProfile -NonInteractive -File ./tools/Invoke-Alpha.ps1`. The Windows host supplies Git, PowerShell 7.4 or later, Visual Studio with the Windows SDK and coverage tools, and .NET SDK 10.0.403. This command fetches [CMake 4.2.3](https://github.com/Kitware/CMake/releases/tag/v4.2.3), [FFmpeg and FFprobe 9.1](https://github.com/GyanD/codexffmpeg/releases/tag/9.1), [Pester 5.7.1](https://www.powershellgallery.com/packages/Pester/5.7.1) and [PSScriptAnalyzer 1.25.0](https://www.powershellgallery.com/packages/PSScriptAnalyzer/1.25.0). It checks each archive against a pinned SHA-256 before extraction, runs the headless suite in CI mode, then restores the environment and removes the temporary tools. Use `Test-Windows.ps1` with installed tools for ordinary development.

The manual alpha job has no signing or publication step. Ordinary branch pushes and pull requests run the [repository and security checks](Windows-release-review.md#gitea-publisher-contract). A protected version tag starts the separate [Windows release workflow](../.gitea/workflows/release.yaml). Run the other profiles explicitly on the indicated machines.

For a targeted run use `./tools/Test-Desktop.ps1 -Desktop -Hardware -Format` or `./tools/Test-Package.ps1 -Desktop -Hardware` after the native Release build. Desktop profiles are temporary and separate from user settings. Hardware coverage uses digital silence, with no change to the system volume or selected endpoint. Inspect fresh TRX and Cobertura reports under `out/desktop-tests`. The gate rejects missing reports, skipped cases, test counts below the suite minimum and conflicting coverage attachments.

The x64 solution places the player and WinUI host under `bin/x64/Release`. Core, Graphics and UI test assemblies go under each test project's `bin/Release`. The desktop and changed-line coverage scripts temporarily clear the shell's `Platform` variable to preserve this mapping. For a manual rerun, pass the exact test DLL from the build log to `dotnet test`. A project-level `--no-build` command in an x64 developer shell can pick up an older assembly under `bin/x64/Release`.

### Changed lines

On an interactive Windows workstation, run `./tools/Test-ChangeCoverage.ps1 -Base (git merge-base origin/main HEAD)` after completing the local build for a pull request. Use the exact comparison commit as the base. The reviewed revision defaults to HEAD. An isolated review may supply a complete Git tree hash with `-Revision`. The command checks the worktree before and after measuring, including untracked files. Do not build concurrently or reuse binaries from another checkout.

The separate pass uses Microsoft Code Coverage for native Debug and managed Release, including the real player, protected dialog and silent hardware session. It joins the changed lines under `src` to executable C#, C and C++ source locations and counts each line only once. Inspect `out/change-coverage/<run>/changes.json` for the revision, missing lines and files with zero sequence points. Review those files manually. The comparison fails below 80% before rounding. This profile is a local check. Hosted enforcement still requires an interactive runner. HLSL, XAML and PowerShell use separate validation and do not contribute to this measurement.

### Scripts and fixtures

Run `pwsh -NoProfile -NonInteractive -File ./tools/Test-Script.ps1` for the PowerShell gate alone. The analyzer runs the command lookup rules separately to avoid concurrent access to its command cache. The remaining rules run together. This preserves every rule and fails immediately on errors or findings. Negative fixtures in a temporary directory require the expected violations and failing process exits.

### Windows promotion rehearsal

After building the native Release targets, run `./tools/Test-PromotionGuards.ps1` locally. The script uses the committed revision in a private clone and the current native Release files. Supply `-SigningModule` if the pinned Windows signing helper lives outside the sibling standards checkout. No signing credentials, tag push or running player are needed.

The first check injects a shader compiler error and requires the package command to stop before writing a stage record. The second adds a single failing Core assertion and requires the desktop command to return an error with exactly that failure in its test report. Each command must succeed after the fault is removed. Inspect the revision, logs and TRX reports under `out/guards`. A failed rehearsal leaves its clone there for diagnosis.

The regular [publication tests](../tests/Publication.Tests.ps1) also simulate failed build and verification jobs on the correct run and require both signing and publication to stop before any release write.

## Flow, Deep Focus and Less melody

On a Windows 1.1 development build, start in Flow with visuals off. Leave the volume unchanged and turn on **Settings → Deep Focus** during a melody. The label should show the pending change until the next available bar reaches the output. Listen for fewer high doubles and a quieter lead while the beat stays at 120 BPM. Turn Deep Focus off while **Stay here** is active. Check that the label reads **DEEP FOCUS → FLOW** and the held groove stays in Deep Focus. Select Deep Focus to cancel, then queue Flow again and replace it with **Less melody**. Pause, adjust the volume and resume. The pending selection should survive. Choose **Release** and check that Less melody starts once on the next available downbeat without a restart or a gap. Hold again, queue Flow and choose **Move on**. Expect one eight-bar answer in Flow at the same tempo. Repeat at 48 and 96 kHz.

For [#28](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28), compare matched sessions while coding and record whether returning to Flow restores the detail you missed. Keep the build, seed, source rate, output device and switch times with the [continuity evidence](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29). The portable test uses a simulated player and cannot establish listening preference or physical continuity.

## Audio and long runs

Run `ctest --preset windows-study` for Pester including the short master, negative codec fixtures, listening packet, release metadata and archive checks. Run `ctest --preset windows-candidate` for the full Blue Hour reference and meter windows. See [the score](Blue-Hour.md) before reviewing any change to a fixture. Both runs print the new folder under `out/regression`. Keep `Blue-Hour.flac`, `Blue-Hour.json` and `measurements.json` together. The export records the render build, encoder and probe versions and hashes. The check records the seed, reference and rendered content versions, expected and decoded sample hashes and each measured window. For a failed meter check, use the named window's start and duration in seconds to replay the passage in the retained FLAC. A render failure can leave only the diagnostic report. Reviewing an existing file with `-Path` leaves it and its reports untouched.

| Physical test | Duration | Evidence |
| --- | --- | --- |
| `ctest --preset windows-mix --output-junit "$PWD/out/windows-x64/mix.xml"` | Two seconds per combination | Compare both native source rates on active 44.1, 48 and 96 kHz Windows stereo mixes. Submit only silence. |
| `ctest --preset windows-audio --output-junit endpoint.xml` | Seconds | Start, drain, muted interruption, deliberate retry and negotiated device format. Use `UNDA22_TEST_MIX_RATE` to require a specific default mix such as 44100, 48000 or 96000. |
| `ctest --preset windows-continuity --output-junit continuity.xml` | 65 seconds | Exercises the actual hold and move path at musical boundaries. |
| `ctest --preset windows-workday --output-junit workday.xml` | 8 hours | Repeats musical controls under normal workload. Record the build, calls and user actions alongside the test log. |
| `ctest --preset windows-stability --output-junit stability.xml` | 24 hours | Records five-second samples of frame count, clock error, CPU, private memory, handles, queue state, late renders and underruns. |

The continuity presets monitor the native player process. A lost route ends the run without reconnecting on another device. Measure deliberate interruptions separately. Require zero underruns, advancing frames, under 2% total machine CPU and under 512 MiB private usage. After a one-minute warm-up the test also rejects an increase above 16 MiB or eight handles. The hardware suite automatically checks the 65-second report. Validate the long reports separately with `./tools/Test-Continuity.ps1 -Report workday.xml -Duration 28800` or `./tools/Test-Continuity.ps1 -Report stability.xml -Duration 86400`. Add `-MixHz 44100` or `-MixHz 48000` to require a particular endpoint. The long presets keep up to 4 MiB of test output so the report includes every row.

The fast playback lifecycle test also simulates headphones being replaced by speakers while the client is closed. The same-device media command must reject that replacement, a missing default and a stale Play after a loss. The muted endpoint case waits for Stay here at 96 kHz and Move on at 48 kHz. Each run requires new frames after a same-device media resume, rejects media Play after interruption and verifies that only explicit Play advances the clock again. The held phrase and queued Less melody request or the active Move on response must survive recovery. For a physical check, pause on headphones, disconnect them and send media Play after Windows selects speakers. Require a paused status and no speaker output. Check the current destination before pressing Play in Unda22. Repeat during playback and after reconnecting.

The full `windows-mix` preset checks six combinations. Run it during compilation and retain the build interval alongside the report. Import `./tools/Delivery.psm1` and run `Assert-UndaMix -Report ./out/windows-x64/mix.xml` to require all six. The combined `Test-Windows.ps1 -Hardware -Candidate` check retains its 44.1 and 48 kHz endpoint requirements and now verifies both sources on each. Its four results are under `out/acceptance`.

On a workstation with only 48 and 96 kHz mixes, run this subset and keep the 44.1 kHz checks open. The test names list the Windows mix first and the synthesis rate second. Missing outputs fail the requested cases. The check leaves the Windows default and device settings alone.

```powershell
Import-Module ./tools/Delivery.psm1
ctest --preset windows-mix -R '^mix\.(48000|96000)\.' --output-junit "$PWD/out/windows-x64/available.xml"
Assert-UndaMix -Report ./out/windows-x64/available.xml -MixHz 48000, 96000
```

For each combination the worker streams seed 22 through the production queue using real WASAPI packet sizes. At 48 kHz it starts with eight blocks of 1,024 frames and submits 96,000 frames. At 96 kHz it starts with eight blocks of 2,048 frames and submits 192,000 frames. After the five-millisecond gain ramp, every sample before Windows conversion must match an independent one-shot render at the same rate. Only silent buffers reach the endpoint.

The report records the interval from Start to the first refill, the driver's reported stream latency, queue underruns and test process CPU during playback. The CPU timer can round to zero on a short run. Use longer traces for a CPU budget decision. A zero driver value does not prove zero acoustic latency. Use the separate default-device test for the complete player, interruption and deliberate restart.

[The trace check](../tools/Test-Continuity.ps1) requires the exact case, a successful exit and one observation within 250 ms of every five-second mark. It checks a consistent mix, reconciles the frame count with the stated drift and checks Hold and Move at 25 and 55 seconds in each minute. It also compares the source frames between adjacent samples with the actual elapsed interval. Both the cumulative clock and each interval must stay within 250 ms plus 500 parts per million of the measured time. This catches a short stall late in a long session while allowing gradual device clock drift. For the long runs it flags quarter averages rising in every quarter after warm-up by a total of at least 1 MiB or two handles. Review smaller trends and single jumps as well. A completed short test cannot substitute for a longer one. An isolated process trace requires its original binaries, start record, empty error log and a matching exit receipt with the CSV digest.

The fast `engine.music` test checks the three listening seeds (22, 271828 and 590477) in Flow. Starting at 12:00, it compares every eight-phrase passage with all earlier passages in the same and previous performances. A match requires the same bass notes, pad voicings and lead notes with their timing across 64 bars (2:08), even when the pluck or dynamics differ. The 519 windows start on phrase boundaries and include the last complete window in each hour. The shared opening, shorter returns and deliberate holds are outside this test.

For the [blind study](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28), use a fresh private folder and the Windows player’s default 96 kHz source. Keep the 48 kHz regression reference separate.

```powershell
$study = (New-Item -ItemType Directory -Path ./out/study).FullName
foreach($seed in 22, 271828, 590477)
{
   ./tools/Export-BlueHour.ps1 -Seed $seed -Seconds 3600 -SourceHz 96000 -OutputPath "$study/take-$seed.flac"
}
./tools/New-ListeningSet.ps1 -Directory $study
```

Keep each report with the original FLAC. Compare its engine hash with the tested player’s `unda22_engine.dll`. The three takes must use the same engine, renderer and source rate, preserve all decoded samples and measure within 0.2 LU. Give the listener only the `listen` folder. Keep `order.json` private until they record the next morning’s choice. Compare with a familiar mix at a matched level and a quiet session. Review DJ notes separately in the live player. Automation cannot grade musical fatigue or focus.

### Workday with shader load

Run `./tools/Test-Desktop.ps1 -Hardware` for the first minute. Run `./tools/Invoke-Workday.ps1 -Seconds 120 -SourceHz 96000` and repeat with `-SourceHz 48000` for a comparison that includes the scaled player sizes. Run `./tools/Invoke-Workday.ps1 -Seconds 28800 -SourceHz 96000` on each reference machine for the eight-hour session. The [launcher](../tools/Invoke-Workday.ps1) copies the solution's Release test output to a new folder under `out/workday` so local builds can continue. Keep the endpoint and GPU available.

The [workload](../tests/Unda22.Graphics.Tests/WorkdayTests.cs) uses seed 22 and zero gain. It alternates Stay and Move every 30 seconds. Every ten minutes, it exercises four Direct3D surfaces in sequence. Full-screen buffers measure 3840 × 2160 and 5120 × 2160. The 648 × 280 and 341 × 901 player panels use 125% and 150% scale, producing 810 × 350 and 512 × 1352 buffers. The one-minute check covers the first two surfaces.

[Cadence tests](../tests/Unda22.Graphics.Tests/CadenceTests.cs) replay short delays seen while compiling. They feed seven 27 ms updates and a 132 ms gap into the 810 × 350 renderer at both source rates. They also compare rendered pixels between readings, preserve the measured spectrum peaks and check that a stalled source stops drawing. Keep the same 10% tolerance for the real hardware run.

Each surface opens on the eclipse, switches live to Spectrum and Stereo VU, simulates coverage, resumes on the eclipse and closes. Both meters use real pre-gain stereo samples. The log counts changing meter values separately from frame submissions. Check for zero draws when covered or closed and frame rates within 10% of the active 60 or 30 FPS target after 500 ms of settling. After settling, sample the target on each player refresh during Spectrum, VU and resumed drawing. Integrate seconds at 30 FPS and 60 FPS to get the expected frame count. A return to 60 FPS within the observation window still counts as fallback. Review fallback samples and seconds separately from sustained 60 FPS. Earlier receipts without interval timings use the original final-target check and report no duration.

The test records the smallest queue depth seen on the existing player refreshes, including the Stay and Move command snapshots and the first 500 ms of settling, plus the refresh count and longest gap since the previous row. It requests a refresh every 25 ms with a surface and every 200 ms without one. Scheduling can stretch those gaps. Convert frames to time at the source rate. Compare each five-second minimum with changes in the cumulative late-render count. A late render took longer than its 21.33 ms of music. The queue may still contain nearly two seconds of sound.

Review `MinBufferedMs`, the first window ending at that minimum (`MinBufferedWindowEnd`, in seconds), `MaxPollGapMs` and `BelowBlockWindows`. The latter counts windows with less than one block left at a refresh, below 1,024 frames at 48 kHz or 2,048 at 96 kHz. A low reading calls for investigation. Shorter dips can occur between refreshes. Keep the separate requirement of zero underruns. New runs require these fields. To inspect older evidence, omit `-RequireBufferSamples` and expect nulls for unavailable statistics.

Keep `start.json`, `workday.csv`, `gpu.trx`, `verified.json` and the binary copy together locally. Recheck using `./tools/Test-Workday.ps1 -Report "$run/gpu.trx" -Binaries "$run/bin" -Seconds 28800 -SourceHz 96000 -RequireBufferSamples`. The [reader](../tools/Test-Workday.ps1) verifies the trace and five binary hashes, elapsed time, source frame progress, a steady Windows mix rate, phrase acknowledgements and the surface sequence. A complete eight-hour run has 5,760 samples, 960 phrase acknowledgements, 192 surfaces and 384 live switches. Earlier 96 kHz eclipse-only receipts can be inspected without `-SourceHz` and report zero switches. For the original 48 kHz eclipse-only study, use the verifier from its own revision. Those traces omit the source rate.

This is an offscreen composition workload. Record actual call and compilation intervals separately, without names or content. Use the desktop tests for panel binding, real occlusion and window controls. Check scanout on physical displays, listen for gaps at normal volume during a real coding session and use the native stability run for resource limits.

## Visuals and accessibility

The [opening score test](../tests/Unda22.Graphics.Tests/EclipseScoreTests.cs) renders seed 22 offline at 48 and 96 kHz. It samples the engine every 25 ms for 360 bars and checks the visual clock against elapsed music time. For the first kick, quiet passage, build, resolution and release, compare the hardware capture with a second frame at the same time without musical events. More than 1% of pixels must change in each pair. The first kick must affect the water while leaving the upper sky unchanged. The 96 kHz files add `-96000` to the scene name. Use a new capture directory for each run.

FXC compiles both stages for shader model 5.0 with warnings as errors. The player loads embedded bytecode. D3D11 WARP and hardware use the same shader and constants. At 1280 × 720 the test compares the mean red, green and blue of each of 16 tiles against [the reference capture](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20#issuecomment-14566). Allow four 8-bit values per channel per tile. The suite also exercises portrait, widescreen and ultrawide scenes, frame suppression, a failed present and a fresh surface. Raw GPU captures are top-down BGRA8.

Check that the elapsed clock uses submitted music frames at both source rates. Pause, let time pass and resume. Close to the tray while playing and verify that the display catches up on return. Keep the status announcement separate so the clock stays quiet in Narrator. The private layout tests advance past an hour and a day at enlarged text sizes and check for clipped labels or moving controls.

The [mini player test](../tests/Unda22.PromptHost/MiniPlayer.cs) in `ResizePlayerContinuously` exercises the light and dark themes at 100%, 150% and 200% text with a simulated clock at 25:01:01. At 0%, 9%, 25%, 74% and 100% volume, only the thumb and the percentage should change. Check the track, readout area, clock, transport and directions against their starting bounds. The buttons must stay the same height as the directions change, including **Cancel hold** and **Move queued**. When text returns to its original size, the tray window must shrink back to the last row and its padding. Repeat with the Windows text size setting and a physical slider drag during desktop review.

The private host also simulates loss of the active output and a wake from pause at 25:01:01. It checks the held phrase, the stationary clock and one change to the accessible warning. A queued media command must leave the music paused. The output instruction and Play must fit together, including after scrolling at enlarged text sizes. Pressing Play must restore the previous volume and hold, resume the clock and show the replacement mix rate. The offscreen package check requires all eight text cases and the continuous resize sweep. Repeat the recovery with headphones and real sleep on both test machines.

The About test invokes James Maes, KofTwentyTwo and Project through their WinUI automation peers with a local browser substitute. It checks the three destinations and a selectable address when the browser cannot open the brand or project page. Repeat with graphics missing. No external navigation should happen when opening About or reading the credits.

Inspect `about-large-links-licenses.png` and `about-large-links-licenses-end.png`. With doubled text at 340 × 360, the credits must fit inside the window and scroll vertically in one focusable region. The automation test scrolls to the final license and checks that dismissal returns focus to **Credits and licenses**. Repeat with Tab, Enter, Page Down and Escape on a physical keyboard.

The desktop and portable runs resize the real player below its minimum, change the volume to 35% while paused and leave a Move queued. After closing to the tray, reactivating and quitting, they launch a fresh process with the same test profile. The saved rectangle must measure 340 × 360 effective pixels at the player’s actual DPI, within one physical pixel per dimension. Check identical screen bounds, restored gain, a quiet Ready state and no stale Move. The test report must include one matching size and one successful restart. Separate Core cases cover scaled and negative-coordinate work areas. Repeat on physical monitors with different scales for the device matrix.

The desktop and portable tests omit one assembly at a time from isolated player copies. One case omits `Unda22.Graphics.dll` and another omits `Vortice.Direct3D11.dll`. Selecting a display must leave the player usable with a visible explanation and no full-screen window. With hardware enabled, each case starts at zero gain and checks the audio clock before, across and after the failed request. Require zero presents, zero underruns, zero late renders, a working Pause button and a normal exit. This does not simulate a driver reset or physical unplug.

Check the native window count before requesting full screen and again after the error. A failed WinUI constructor can leave an invisible, untitled window that UI Automation cannot find. The player must own only its original WinUI window and exit normally within eight seconds of Quit.

Run `Test-Desktop.ps1 -Desktop -Hardware` on an unlocked, unobstructed desktop. Leave the pointer still so the controls can hide. Repeat on each target display. The instrument checks sample contrast at each of the 24 × 28 cell centers and four corners inside each illuminated face at physical display scale. They report the player binaries, dimensions and DPI without saving screenshots.

- `FitsEmbeddedMeters` switches between Hi-Fi Spectrum and Stereo VU while paused at the default size, maximized, tall and wide. It measures the artwork against the player background after the layout settles. The test checks that the VU faces survive each resize and that both instruments occupy the same size panel. Tall and wide windows are limited to the available desktop.
- `ReleasesFullScreenWindowAfterExit` waits for a Blue Hour frame and switches directly to Hi-Fi Spectrum and Stereo VU while paused. It then invokes **Exit full screen** and checks the original window count. Offscreen fixtures never open a full-screen player.

The missing-library checks require the target release channel to be idle. They use temporary profiles, disable startup update checks and attach to the newly launched process by ID. The full media-key and lifecycle test still requires all Unda22 players to be closed.

The [live region probe](../tests/Unda22.UiTests/LiveRegionProbe.cs) listens for Windows UI Automation events only within the test window. For each missing renderer, require an event from the polite visual notice with the complete visible message. Check that the Visuals tooltip and accessible help match the notice. Choose **Off** and verify that the warning disappears and both forms of help describe the available scenes again. The private chooser test checks the same controls with a simulated display failure.

In the live playback tests, require the output warning and Playing events in order for each recovery, then Paused and the warning on wake from pause. Keep the [screen reader check](https://learn.microsoft.com/en-us/accessibility-tools-docs/items/uwpxaml/text_livesetting) separate. With Narrator, confirm that the message is understandable, the keyboard focus stays on the current control and a single action produces no repeated speech.

The offscreen player simulates a lost device, unsupported format, missing default output, stopped Windows Audio service and busy device in one pause. Expect one status change per new warning, with Play still required. Check the short action in the mini player and the detailed advice in the tooltip, accessible help and open Listening guide. Repeat with physical devices to verify the actual Windows error, the selected output and the sound after retry.

The [opening score test](../tests/Unda22.Graphics.Tests/EclipseScoreTests.cs) runs with `-Hardware`. It renders all 360 opening bars of seed 22 offline and samples the native engine every 1,200 frames. At 16.025, 480.025, 540.025 and 718.025 seconds it saves paired 1280 × 720 images. The control receives the same sample positions with the musical event word cleared. More than 1% of the pixels must respond at each comparison.

At the resolution the test removes one signal at a time. Bass and afterglow must each change more than 100 pixels in the bottom quarter and none in the top half. Pluck and lead must do the reverse. Changing harmony or the long arc must affect both regions. The intervening strip contains the moving horizon and is outside these regional checks. The comparison measures the response at selected moments. It does not grade musical quality or replace reviewing motion on a display.

The hardware suite blocks binding a new D3D11 surface for over a second while the real endpoint plays muted. It exercises rejected shader input, injects a device-removed HRESULT through the graphics library, then requires a new hardware draw at the current music position. This simulates an error without resetting the display driver. The fast suite covers older audio snapshots, the 60 to 30 FPS fallback, recovery and the reduced-motion cap.

Use `-Desktop` with Explorer running. UI Automation gives the Play control focus in each layout. The test posts Tab and arrow messages to the focused child of its own window after checking the owner and root handle. It requires keyboard focus, visibility and a nonempty accessible name on all seven controls in sequence. Arrow keys must change volume by one step and restore mute while paused. No desktop-wide keyboard input is generated.

The [player contrast tests](../tests/PlayerContrast.Tests.ps1) run with the PowerShell suite. They check the declared dark palette against the [text](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html) and [control](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html) thresholds of 4.5 to 1 and 3 to 1 respectively. They verify the [Windows contrast theme](https://learn.microsoft.com/en-us/windows/apps/design/accessibility/high-contrast-themes) color pairs for text, icons, volume and the normal, hover and pressed states of Play. On each physical host, switch between a light and dark contrast theme while the player is open. Inspect the title bar, focus, disabled controls, slider, hover states and dialogs. Restore the previous setting. Markup checks alone cannot confirm the displayed result.

The [layout cases](../tests/Unda22.UiTests/LayoutTests.cs) load the real player XAML, view model and resize logic in the private WinUI host. A simulated endpoint supplies a pending move, a full volume readout and a 44.1 kHz output. At client widths from 320 to 640 effective pixels the host enlarges the text to 100%, 125%, 150% or 200% of its starting size. The test checks the bounds of 14 elements, untrimmed text, usable slider width and access to the deck and Quit after scrolling. If an audio component is missing, require the clock to collapse and keep checking the other 13 elements. With `-Hardware`, inspect `layout-*-top.png` and any corresponding `layout-*-end.png` in the desktop results. The fixture leaves the system settings alone. Check Windows text scaling, mixed-DPI displays, focus visuals and Narrator on both physical hosts.

Each of the eight text layouts also [replays the DJ notes](../tests/Unda22.PromptHost/MainWindow.Notes.cs) with and without artwork. The test uses the native event words from seed 22 at 96 kHz, sampled 25 ms into the indicated seconds. Queue Hold at 1 s, release at 17 s and Move at 47 s. Check the same notes across Pause and the new cue after each transition. Compare the displayed text with its automation name. At 1:52 check that the first lead entrance is announced on A. At 11:52 the melody rests. Verify that hover text and accessible help both follow the score. Inspect `layout-*-entrance.png` for readability. Each note must remain readable without announcing every bar. The title, direction buttons, transport, volume slider, readout, Quit and visible artwork must keep their positions and sizes within one effective pixel. Check `layout-*-held.png` for wrapping. These layout captures reserve an empty panel for the visual. Use the composed captures below to inspect the actual shaders.

For the later phrases, compare seeds 22 and 590477 with the same requests. At 22:08 seed 22 is in a steady groove while 590477 is near the crest. At 24:16 the roles reverse. The Core tests replay both pairs at both source rates and check the bar countdown against the submitted position.

The [audio recovery test](../tests/Unda22.UiTests/LayoutTests.cs) starts a paused 96 kHz engine, then checks separate private copies missing `unda22_player.dll` or `unda22_engine.dll`. Inspect `layout-*-recovery.png` at widths of 320 and 560. Expect repair guidance, no sample rate or DJ notes, disabled playback and visual controls, and working Settings and Quit buttons. A lost output with a working engine must still allow an intentional restart. The desktop test also checks the installed player’s bindings in a private copy missing the player DLL.

The resize test changes one live WinUI tree through 28 widths × 25 heights plus 18 examples with and without artwork. It checks panel dimensions, the full viewport, controls and footer, including minimum and default sizes, both sides of layout thresholds, wide and short screens, and 4K portrait and landscape. With standard text the test rejects unintended scrolling. The test also invokes the real chooser options against a private callback to check immediate style changes, placement and Off without taking over a monitor.

The [Visuals test](../tests/Unda22.PromptHost/MainWindow.Picker.cs) opens the same WinUI flyout at 740 × 850, at 320 × 340 with standard and doubled text, then at the original size. The enlarged case simulates a long monitor label. For still images the private host disables the flyout transition and waits for two rendering events. Run `FitsVisualChooser` again with `UNDA22_CAPTURE_DIR` unset to exercise normal transitions.

Check `visuals-tall.png`, `visuals-compact.png`, `visuals-large.png`, `visuals-restored.png` and their `-end` images. The first image must show the open menu with focus on **Show in** and the last must show focus on **Off**. Reject images taken mid-transition. The menu should center in short windows and return to the button in tall ones. Each focused choice needs a complete outline. Dismissing the menu must return focus to Visuals without changing the scene. On physical displays, repeat with Tab, Shift+Tab and Escape and check that clicking outside the menu dismisses it.

The same test opens the menu from the [full-screen controls](../src/Unda22/FullScreenControls.cs). Inspect `visuals-controls-*.png`. At 320 × 340 with doubled text, **Visuals** should sit above **Exit full screen   Esc**. Both buttons and the focus outline must fit. Widening the window or restoring normal text should put them back on one row. The test also hides the controls, resizes just below the measured row width, then reveals them and widens the window past that threshold.

The [Settings test](../tests/Unda22.PromptHost/MainWindow.Help.cs) links the player menu and uses WinUI automation peers for DJ notes, splash, next-launch rate and theme. It reloads preferences from a temporary file. A local callback records all three help addresses without opening a browser. Verify the selectable address when Windows cannot open a link and the absence of late dialogs after dismissal. The guide must prevent a concurrent update check, and the manual check must keep ownership when a browser request fails. Require this test in both the desktop and offscreen package reports.

At 340 × 360 the same test compares six tooltips with their accessible help and the Listening guide. It checks the accessible labels for tempo, key and pitches, initial focus and vertical scrolling at normal and double paragraph size. It verifies that the guide respects the DJ notes preference and keeps the passage displayed at opening while the player moves on. Inspect `guide-compact.png`, `guide-end.png`, `guide-large-end.png` and their `guide-notes-` counterparts.

For [pointer placement](../tests/Unda22.PromptHost/MainWindow.Hover.cs), use an unlocked, idle Windows test desktop after building the Release test projects. Park the pointer on the target display. This opt-in check raises a temporary foreground window, moves the pointer inside it without clicking, and returns the pointer if the test still controls it. Leave the mouse and keyboard alone until the window closes. The linked host uses a simulated music clock and opens no audio stream.

```powershell
$previousHost = $env:UNDA22_PROMPT_HOST
$previousHover = $env:UNDA22_HOVER_TEST
try
{
   $env:UNDA22_PROMPT_HOST = (Get-Item 'tests/Unda22.PromptHost/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.PromptHost.exe').FullName
   $env:UNDA22_HOVER_TEST = '1'
   dotnet test tests/Unda22.UiTests -c Release --no-build --filter 'FullyQualifiedName~KeepsHelpAndUpdatesSeparate' --logger trx
}
finally
{
   $env:UNDA22_HOVER_TEST = $previousHover
   $env:UNDA22_PROMPT_HOST = $previousHost
}
```

Keep the twelve pointer measurements from the report. At 560 × 470 and 340 × 360, require pointer entry and exit, readable help matching the accessibility text, a popup inside the display work area clear of the pointer and dismissal on leaving. Start at the left edge of the work area to reproduce the Blue Hour border clipping at 125%. Repeat at each physical display scale. The simulated font changes in the offscreen test cover reflow separately.

The [quiet volume test](../tests/Unda22.UiTests/LaunchTests.cs) runs in the desktop and portable suites. It mutes at 7%, quits, and checks that the same isolated profile opens at zero. Unmute must restore 7%. The test then lowers the slider to 1%, presses Left to reach zero and checks that Unmute restores 1%. The slider, percentage and accessible action must agree without starting playback.

For the [volume drag](../tests/Unda22.PromptHost/MainWindow.VolumeDrag.cs), use the same idle test desktop with the left mouse button set as primary. The target work area must fit at least 1200 × 470 effective pixels. This separate opt-in raises the silent player and presses, moves and releases the mouse on its slider. Keep the desktop free until the test window closes. The test stops if it loses focus or the pointer leaves its control. The ordinary resize test runs offscreen without mouse input.

```powershell
$previousHost = $env:UNDA22_PROMPT_HOST
$previousDrag = $env:UNDA22_VOLUME_DRAG_TEST
try
{
   $env:UNDA22_PROMPT_HOST = (Get-Item 'tests/Unda22.PromptHost/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.PromptHost.exe').FullName
   $env:UNDA22_VOLUME_DRAG_TEST = '1'
   dotnet test tests/Unda22.UiTests -c Release --no-build --filter 'FullyQualifiedName~ResizePlayerContinuously' --logger trx
}
finally
{
   $env:UNDA22_VOLUME_DRAG_TEST = $previousDrag
   $env:UNDA22_PROMPT_HOST = $previousHost
}
```

Keep the three measurements for 560 × 470, 340 × 360 and the widest player that fits up to 1440 × 470. Each run drags from 0% to 25%, then to 74%, 100% and back to mute. Require intermediate changes, a stationary title, track and controls, and agreement between the pointer, thumb, percentage and player volume at each stop. The host restores the pointer only while it retains control. In `ReadsListeningGuideWithKeyboard` and `OpensOneQuietPlayer`, check the keyboard reports for the same stops using the arrow keys, steady focus and a return to mute in normal and compact layouts.

The desktop and portable suites require `ReadsListeningGuideWithKeyboard`. It opens the guide in normal and compact windows, sends Page Down, Tab and Enter to the test player's focused input window and checks that focus returns to Settings. It uses a muted, paused player with a temporary profile. With a physical keyboard and Narrator, repeat at 200% Windows text size. Confirm that the arrow keys scroll, Tab reaches **Done** and Narrator reads the tempo, key and sharp notes without announcing the separators.

The desktop and portable suites also require `DismissesAboutAndRestoresFocus`. It opens About twice in the player and repeats with a temporary copy missing the graphics library. The test waits for the eclipse or fallback, sends Escape to the test window on the first visit and invokes Close on the second. Both paths must return focus to Settings without starting music. The report must identify both render paths.

`RestoresVisualsInPlayerOnStartup` checks five quiet launches using two private profiles. Leave the test window uncovered. Blue Hour must appear after the splash closes on its own and on a first launch with the splash disabled. The test selects Hi-Fi Spectrum, Stereo VU and Off in turn, quitting and reopening the player after each choice. A visible player surface must present its own frame and then stop drawing while the music is idle. A style switch must present a new frame. Starting with Off must create no surface or frames. Each launch must keep playback stopped and leave full screen closed.

On an available interactive desktop, the restart test opens Activity log twice from the compact player. It requires both selections to appear in the same live log window, then quits with the viewer open. Record the window lifetime result without copying the contents of the log.

[RestoresAndFiltersActivityLog](../tests/Unda22.UiTests/LaunchTests.ActivityLog.cs) checks the AppKit window in an isolated profile. Pause Follow for a refresh interval, inject a test error with a continuation line and an ordinary recovery entry, then resume and toggle Errors only. Minimize and reopen the log through Settings. The window handle must stay the same. With hardware tests enabled, the muted player must show the Windows stream and buffer and its listening clock must advance with Follow paused. The separate WinUI fixture captures only a blank test log in dark and light themes. Keep device names and paths out of shared reports.

The private overlay test exercises the same Blue Hour shader in startup and About at four sizes. Require the first About view to show the untrimmed creator credit without opening a flyout. It checks the version, short build ID, channel and synthetic endpoint labels. Ordinary local builds show `Unpublished`. At 340 × 360, the host doubles text sizes and checks the creator credit, build details, device roles, dismissal and both About links. Repeat manually with Windows text scaling and Narrator. Real Windows render and capture metadata is queried separately and never included in the screenshots. The test checks dismissal, empty and denied scans, and late results after Skip. For an installed or portable build, compare both footers with the package version, source revision and UTC date supplied to `New-PackageStage.ps1`. Use the same `-PublishDate` when rebuilding that package. The local reproducibility check passes one date to both builds.

The [timed startup tests](../tests/Unda22.PromptHost/MainWindow.Startup.cs) advance a private clock without changing Windows settings. At 500 ms, the splash must close with both device queries still pending. Their results must reach the activity log after dismissal. In the default 2.5-second splash, the test releases seven synthetic devices after 1.1 seconds. At 340 × 360 and double text size, check every device name against both scroll areas and the window. Inspect `splash-page-first.png` and `splash-page-last.png` alongside the other captures. The [page calculation tests](../tests/Unda22.Core.Tests/DevicePageTests.cs) cover rounding, spacing and exhausted time budgets.

To check the finished pixels while listening, run `./tools/Test-Desktop.ps1 -Offscreen -Format` after the native build. Use a signed-in Windows 11 session with Direct3D and Windows Graphics Capture available. This launches only private WinUI fixtures, without opening an audio device or activating the player. The fixture shares the player's DPI manifest, XAML layout and renderer. It reads its own offscreen window after composition, never a monitor. Inspect `panel-*.png` and `offscreen.trx` under the new `out/desktop-tests` directory. The report records the client and panel dimensions in physical pixels and the composition scale. A missing capture fails the run.

The test switches scenes at a fixed playback position in four player sizes and four borderless windows. The latter use 2000 × 843, 1080 × 1920, 3840 × 2160 and 5120 × 2160 physical pixels. The report must contain all 24 combinations. A smaller window with a matching panel fails the size check.

Windows can briefly return the previous scene after a switch. Each composed frame must match the selected scene alone. A full-level signal lights all 672 spectrum cells. The test checks each cell and the margins, compares the areas of the two illuminated VU faces, and checks the dark eclipse, its bright edges and reflected light at two depths in the water. The same test runs under `-Desktop -Hardware`. Use the physical desktop checks below for monitor transitions.

The [composition tests](../tests/Unda22.Graphics.Tests/CompositionTests.cs) query the matrix on real DXGI swap chains. The lower right pixel boundary must map to the panel's effective size, including at fractional scale. Separate shader captures check both illuminated VU faces, 24 columns × 28 rows of lit segments, and the eclipse edges. A paused style change or resize must draw once. On a physical desktop, move the player across displays at different scales and confirm that all edges remain visible after resizing, in the player and in full screen.

The [Windows lifecycle test](../tests/Unda22.UiTests/WindowsLifecycle.cs) checks the test player's tray registration, removes only that icon and checks that Close minimizes the same window to the taskbar while the icon is missing. It sends the Windows taskbar recreation message to the callback and requires the icon to return. The test sends the double-click notification directly to the test icon’s callback so a single click cannot mask a broken double-click. It checks the original window handle after hiding, restoring from minimized by double-click, opening the mini player with one click, changing volume there and reopening by a second launch. Quit must remove the icon. The test identifies the icon by the path-based GUID used by H.NotifyIcon 2.4.1. Recheck that mapping and the .NET event window class when updating those dependencies.

For a short [tray check](../tests/Unda22.UiTests/LaunchTests.Tray.cs), set `$player` to the full path of `Unda22.exe` in an idle channel. With Explorer running, run the following from the repository root.

```powershell
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'FullyQualifiedName=Unda22.UiTests.LaunchTests.RestoresOneQuietPlayerFromTray' --environment "K22_UITEST_EXE=$player"
```

The check uses temporary settings and starts no music. It verifies that adjusting volume leaves the mini player open, **Open player** keeps the new volume, and Escape, **Dismiss** and window close all hide the same panel. Windows can decline foreground access for a synthetic tray callback. The short check verifies visibility in that case. The full desktop and portable suites still require foreground restoration separately. Both reports must identify the same six player binaries in the two tray checks. The private layout test also replays deactivation before and after pointer and programmatic activation.

To check live tray playback separately, use the same idle channel with a working Windows output. Keep the test window and mini player free for UI Automation.

```powershell
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=TrayPlayback' --environment "K22_UITEST_EXE=$player" --environment 'UNDA22_LIVE_TEST=1'
```

The [listening clock test](../tests/Unda22.UiTests/LaunchTests.Tray.cs) starts a muted performance in a fresh profile at 48 kHz and again at 96 kHz. It holds the passage, opens the mini player through the tray callback, pauses, resumes and sends a wake notification to the test window. Windows stays awake. The mini clock must match whole seconds of submitted source frames during both stops. **Open player** must restore the same window, time and hold. Check that Play stays in place, the clock stays out of live-region announcements and explicit Play advances the performance again. While the held passage plays muted in the mini player, a second launch must exit successfully, dismiss the mini player and restore the original window with the clock still advancing, the hold active and mute intact. The desktop and portable hardware reports require both rates and the same six player file hashes for each launch.

On each physical desktop, put an editor in front. Double-click the Unda22 notification icon with the player hidden and again with it minimized. Confirm that the original player comes to the foreground and accepts keyboard input. Verify that the music continues and no second window or menu opens. Check the mini player on single click. Adjust volume and confirm that the panel stays open. Confirm Esc and clicking elsewhere dismiss it. Check volume, playback and directions against the full player. Then right-click and choose **Open** from the menu. Repeat with the icon in the overflow panel. A synthetic callback cannot prove that Explorer passed foreground activation to the player.

The desktop, portable and changed-line coverage checks verify the path of the process that opens the player window. Its test result records the SHA-256 of the executable and five owned DLLs by filename. The verifier compares these with the files in that test's output directory. Rebuilding one DLL can change generated WinRT metadata without a version change. Rerun the tests after rebuilding, and retain the matching results for each build.

With both `-Hardware` and `-Desktop`, the app and portable tests enable timing logs only in the isolated profile. The TRX output must show all 26 phases in order. The eleven visible intervals must stay within 10% of the active presentation target. Require zero submissions while hidden, covered by the player's own window, closed, in the tray and after reopening in audio-only mode. The test sends a display-change notification to the test process using the current dimensions, checks the original window bounds, then reopens the shader. After the exit control disappears from the visible UI Automation tree, the first Enter must reveal and focus it without closing the scene. The test dismisses separate scenes with the player's **Visuals** → **Off** command, the scene's own Exit button and Escape while idle. Each exit must restore audio-only operation. The player retains its original bounds.

For the pointer check on an unlocked desktop, use `./tools/Test-Windows.ps1 -Desktop -Hardware -Package -Pointer`. Leave the pointer over the display listed first in the player. After keyboard verification, the control must hide again. The test moves the pointer by one pixel only if both points are inside the foreground test scene. It restores the position if the pointer remains there and the same scene still owns the target. It never clicks. The check requires a visible exit control and a separate pointer result in both reports. Inaccessible input, the wrong foreground scene or a missing result fails that run. Regular live and coverage runs leave the pointer alone and cannot establish pointer recovery.

The test requests a hold and opens the shader for each of two interruptions. First it sends suspend to the player's event window, followed by [automatic wake](https://learn.microsoft.com/en-us/windows/win32/power/pbt-apmresumeautomatic) on the main window. Then it sends automatic wake alone to cover a missed suspend. Repeating wake must leave the shader closed and playback paused. Require a fixed playhead and zero draws until deliberate Play. The same session must continue with mute and hold intact even if [the user-present message](https://learn.microsoft.com/en-us/windows/win32/power/pbt-apmresumesuspend) arrives late. The report requires separate, ordered pause and recovery positions for both paths. The test then operates the player's Windows media session again, pauses and sends one last automatic wake. Require a prompt to check the output, no playback and removal of this session from Windows media controls.

All active phases require a progressing 96 kHz source within 5,000 frames per second of nominal and zero underruns. The report reader recalculates audio and presentation rates from the counts and elapsed times. It rejects incomplete samples, a missing Escape result and contradictions between the measurements and the phase. These short intervals measure application submissions. Verify physical sleep, loss of a device, shell restart, display scanout and longer frame pacing separately.

Measure actual presentation rate on target displays. Inspect DPI changes, unplug, sleep, Explorer recovery, keyboard-only use, Narrator and reduced motion on both the workstation and an 8 GB laptop. Test a real headphone route change at a safe level. Record the Windows mix and verify that sound stays paused until intentional recovery. A rendered image or test of simulated device loss alone cannot verify these behaviors.

## Verify a build before signing

Use a trusted dev build on an interactive Windows test host. Use the tag and original application ZIP digest saved by the build job. Always choose a fresh destination. The following runs the same verification code as the [tag workflow handoff](Windows-release-review.md#build-and-verification) without a Gitea context or signing credentials.

```powershell
Import-Module ./tools/WindowsTransfer.psm1
$verifiedDigest = Test-UndaTransfer -Archive $appZip -Digest $buildDigest -Tag $tag -Destination $verifyFolder
```

The source tests use the checkout. Desktop launch, recovery, restart and tray checks use the imported application. The verifier also runs the Core and WARP suites with copies of the transferred libraries. Keep the separate `tests/Core.trx` and `tests/Graphics.trx` from the verification folder. The full Blue Hour reference uses its engine in a separate render directory. Compare the six player hashes in `desktop.trx` and the engine hash in `Blue-Hour.json` with the imported files. The digest returned on success must match the original build output. Use `Test-Package.ps1` for the separate unsigned packaging and portable tests.

## Published update handoff

Run [Test-PublishedUpdate.ps1](../tools/Test-PublishedUpdate.ps1) on Windows after restoring the checkout. Use one independently verified download of the newest published version on the channel. In `$verified`, keep the original `SHA256SUMS` at the root, the other downloaded assets in `files` and the contents of the matching portable ZIP in `player`. The player and Update.exe supply reference signatures. The default checks stop before launching either executable.

The first command checks the source client. To check the shipped client, obtain `$digest` from `current/Unda22.Core.dll` in the independently verified ZIP and `$publisher` from trusted signing configuration. The second command checks the digest, publisher and timestamp before loading the released Core library in a private test directory.

```powershell
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PublishedCoreHash $digest -ExpectedSubject $publisher
```

For a client with **Install now** (Alpha 7 or later), exercise the ready download separately. The check chooses **Later**, then approves a restart on the same offer. It requires one handoff matching the public package, rejects a second restart or Quit claim, and stops before launching the helper. The test supplies the decisions. With a single release it simulates an older installed version. Record the client and version pair from `published.trx`. Confirm an actual application restart separately on the [installed update matrix](Windows-release-review.md#public-update-verification).

```powershell
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PublishedCoreHash $digest -ExpectedSubject $publisher -PreparedRestartOnly
```

For an upgrade between two signed releases, use the verified target folder as `$verified` and supply the earlier folder as `$previous`. Pass the trusted Core digest from the **earlier** archive. The previous player, helper and client library must match the earlier release. Equal versions, downgrades and channel changes fail before loading the client.

```powershell
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PreviousReleaseRoot $previous -PublishedCoreHash $previousDigest -ExpectedSubject $publisher
```

The [Windows tests](../tests/Unda22.UiTests/PublishedUpdateTests.cs) contact the anonymous Gitea feed. The target version must see no update. The earlier client must select the expected version, revision, checksums, installer and full package. Without an earlier folder the test uses a simulated older identity and labels it in the report.

The manual check first cancels a partial Setup download. The test reads the open file's length at the first positive progress report. Check `published.trx` for a nonzero byte count below the installer size. The test requires no partial file, staged package or installer handoff, and rejects a retry without another check. It then checks again, approves a fresh download and consents to restart. Temporary files stay in the test run's private `transfer` directory.

Automatic installation waits for Quit. Clients with the Install now option also exercise Later first. Alpha 6 and Nightly 20261218 use the original Quit callback. Both contracts allow six seconds for final verification. Each test must hand off exactly one matching package to a test callback. Keep the client and package SHA-256 values from `published.trx`. A successful handoff still requires a separate [installed upgrade](Windows-release-review.md#public-update-verification).

### Isolated update and recovery

To test the actual Windows updater, pass the SHA-256 of the **previous portable ZIP** from the independently verified release manifest. Keep one such ZIP in `$previous/files`. Review the earlier and target release signatures first. This option requires the earlier signed client and the automatic Quit case.

```powershell
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PreviousReleaseRoot $previous `
   -PublishedCoreHash $previousDigest -ExpectedSubject $publisher -ApplyWithPreviousZipHash $previousZipDigest
```

The [private rehearsal](../tests/Unda22.UiTests/PublishedUpdateTests.Apply.cs) runs the earlier Update.exe and its application hooks in a disposable extraction. It retains the portable marker and uses [silent apply without restart](https://docs.velopack.io/reference/cli/content/update-windows). Manual restart stays intercepted. The test requires a truncated package to fail without changing any runtime files. It then applies the full package from the Quit handoff and compares every file under `current` with the verified target by name and SHA-256.

The earlier client also writes a separate test profile. A fresh process verifies the replaced Core library and reads back the volume, window bounds, sample rate, DJ notes, VU selection and update opt-out. Keep `published.trx` and `preferences.trx` together under `out/public-updates`. This exercises the helper and settings format. [Installed MSI and Setup checks](Windows-release-review.md#public-update-verification) still cover the real profile location, shortcuts, registration, launch and restart behavior. Listener portable copies continue to use manual ZIP replacement.

On a Windows desktop with the native Release targets built, add `-VerifyOverlays` to the isolated update command. The private WinUI host loads the player assembly from the disposable copy in separate processes before and after replacement. Each process renders the checkout’s Splash and About screens with the package identity. The test compares both labels with the corresponding release record. It leaves listener windows, settings and playback alone.

Check the About channel and both screens’ version, first nine revision digits and UTC publication date in `published.trx`. The `tests/rehearsal/before` and `tests/rehearsal/after` folders beside that report contain both screens at four window sizes plus enlarged text, creator links and device pages.

### Signed portable player on a Windows desktop

Use an idle release channel. Numbered Alphas and local previews both use the Dev channel. The test opens the real player, checks its screens through UI Automation and quits through the player. It never starts playback. Supply the target portable ZIP SHA-256 from the independently verified release manifest.

```powershell
# Cold start and reopen on the same private profile, without checking the update feed.
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PublishedCoreHash $digest `
   -ExpectedSubject $publisher -VerifyPlayerZipHash $targetZipDigest

# Start the earlier player, quit, exercise private recovery and replacement, then start the updated player.
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PreviousReleaseRoot $previous `
   -PublishedCoreHash $previousDigest -ExpectedSubject $publisher `
   -ApplyWithPreviousZipHash $previousZipDigest -VerifyPlayerZipHash $targetZipDigest
```

Keep `published.trx`. Look for `cold` and `reopen` on one release, or `before` and `after` on an upgrade. Each launch must show its own version, build and publication date from the matching build record on both Splash and About. Both screens must present a new eclipse frame. The private profile keeps zero volume and startup checks disabled across launches. Only the portable copy is exercised. Record installed MSI and Setup results separately.

## Signed installation

On a Windows 11 x64 test desktop, install one verified MSI or Setup package under a standard account. Close the player on that channel. Use the matching `.build.json` from the verified release assets. Set `$player` to the absolute path of the installed `current\Unda22.exe` and `$record` to the absolute path of the build record. From the restored checkout, run the following in PowerShell.

```powershell
$run = New-Item -ItemType Directory -Path "out/installed-tests/$([guid]::NewGuid().ToString('N'))"
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=Installed' `
   --environment "UNDA22_INSTALLED_PLAYER=$player" --environment "UNDA22_BUILD_RECORD=$record" `
   --logger 'trx;LogFileName=installed.trx' --results-directory $run.FullName
if($LASTEXITCODE) { throw 'Installed player test failed.' }
Import-Module ./tools/Delivery.psm1 -Force
Assert-UndaTestRun -Path "$($run.FullName)/installed.trx" -Minimum 1
```

The [installed player test](../tests/Unda22.UiTests/InstalledPlayerTests.cs) compares the player revision, package identity and native library hashes with the build record. It checks the player and updater publishers, then opens the signed player twice with one temporary profile. Keep the desktop unlocked. The test raises its own window so the renderer can present a frame on both the splash and About screen. It checks Skip, both labels, creator credit, support controls, audio device discovery and two quiet exits.

Automatic checks start disabled in the test profile. The test turns them on and back off in Settings, disables the splash and changes volume. A second launch verifies all three preferences. The test removes its temporary profile. Keep the TRX private and share only the result and version labels. Repeat with the other installer on a clean profile. Use the [upgrade matrix](Windows-release-review.md#public-update-verification) for live downloads, installation on Quit, recovery and preservation of an existing profile.

### Check the current signed player online

Use a current installation with access to the public feed and the same verified `$player` and `$record` paths. The ordinary installed test stays offline. This separate test closes the second quiet launch to the tray and selects **Check for updates** from the icon’s context menu. It dismisses the result in the restored player and repeats the check from **Settings**. Both checks must show **You’re up to date** with an accessible **Done** button. The log must show two completed manual checks, no automatic check and no approved download or restart. The opt-out must persist after Quit. A newer release makes the test fail without approving a download.

Keep the player unobstructed on an unlocked desktop. In addition to checking the accessible controls, the test samples the visible message and **Done** button at the monitor’s physical scale. It looks for contrasting text strokes inside both controls and discards the pixels without saving a screenshot. The result check does not cover the pending request. After an overnight display change, restore from the tray and verify that the player and checking dialog paint before the result arrives.

```powershell
$run = New-Item -ItemType Directory -Path "out/installed-tests/$([guid]::NewGuid().ToString('N'))"
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=InstalledFeed' `
   --environment "UNDA22_INSTALLED_PLAYER=$player" --environment "UNDA22_BUILD_RECORD=$record" `
   --logger 'trx;LogFileName=manual.trx' --results-directory $run.FullName
if($LASTEXITCODE) { throw 'Manual channel check failed.' }
Import-Module ./tools/Delivery.psm1 -Force
Assert-UndaTestRun -Path "$($run.FullName)/manual.trx" -Minimum 1
```

### Check automatic updates on a fresh profile

Run this online check separately on current signed Setup and MSI installations. Use an idle test channel and the [signed installation](#signed-installation) paths for `$player` and `$record`. The test provides its own empty profile. Leave the desktop unlocked. Run the matching package inventory check before and after the test.

```powershell
$run = New-Item -ItemType Directory -Path "out/installed-tests/$([guid]::NewGuid().ToString('N'))"
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=InstalledStartup' `
   --environment "UNDA22_INSTALLED_PLAYER=$player" --environment "UNDA22_BUILD_RECORD=$record" `
   --logger 'trx;LogFileName=startup.trx' --results-directory $run.FullName
if($LASTEXITCODE) { throw 'Automatic startup check failed.' }
Import-Module ./tools/Delivery.psm1 -Force
Assert-UndaTestRun -Path "$($run.FullName)/startup.trx" -Minimum 1
```

| Launch | Expected player activity | Action before Quit |
| --- | --- | --- |
| Fresh profile | One automatic check finds no newer version | Turn automatic checks off in Settings |
| Opted out | Automatic checks disabled, no new check | Turn automatic checks back on |
| Re-enabled | One additional automatic check finds no newer version | Leave checks on |

The test checks the anonymous feed independently before each enabled launch and stops if a newer version is available. Only player log entries count toward the results. Each exit must preserve the selected setting. No manual check, download, restart or playback should occur. Keep the TRX private. Use the [installed upgrade matrix](Windows-release-review.md#public-update-verification) to test a real upgrade.

### Verify a Windows Installer upgrade

Use a standard Windows test account with no existing registration, installation directory or shortcuts for this channel. Use two signed releases of the same channel with increasing MSI versions. For each release, verify the MSI, portable ZIP and build record against the trusted release inventory before using them. Save installer logs privately. Run the entire sequence before opening the installed player so the test can detect extra files left behind by an upgrade.

1. Install the older MSI quietly. For a private directory, pass [Velopack's documented `VELOPACK_INSTALLDIR` property](https://docs.velopack.io/packaging/installer) to `msiexec` with the absolute path. Windows Installer can overwrite `INSTALLFOLDER` with its per-user default during a quiet installation. Confirm the actual directory in the log and registration.
2. Require exit code 0. Set `$directory` to that install root and `$msi`, `$portable` and `$record` to the paths of the corresponding release files. Run the read-only check below. It verifies the MSI and cabinet, the single registered product and version, Installed apps entry, uninstall command, both shortcuts and every installed file.
3. Install the newer MSI into the same location. Require exit code 0. Run the check with the newer release files. Confirm that the earlier product is absent and that the old release files now fail the installed product check.
4. Try the older MSI again. Require the launch condition to reject the downgrade. Confirm the log identifies the newer ProductCode in `WIX_DOWNGRADE_DETECTED`. A generic failure code alone is insufficient. Repeat the check against the newer release and require the same registration, shortcuts and payload.
5. Remove the test installation. Verify that both product registrations, the install directory, Installed apps entry and shortcuts are gone. Record the [AppKit upgrade](Windows-release-review.md#public-update-verification) separately.

```powershell
$release = (Get-Content -LiteralPath $record -Raw | ConvertFrom-Json).release
./tools/Test-MsiPackage.ps1 -Msi $msi -Portable $portable -Release $release -InstalledDirectory $directory
```

### Verify an AppKit update on a fresh MSI installation

Use a separate clean per-user installation for this case. Keep the original `$msi`, `$portable`, `$release` and `$directory` from the installation check. Set `$updated` to the independently verified newer release directory on the same channel, containing `SHA256SUMS` and `files`. Keep the original and updated releases outside the installation.

Let the signed player prepare the update. Confirm that closing to the tray leaves the old version in place. Choose **Quit**, wait for the updater to exit successfully and confirm that no player starts. Before relaunching, run this read-only check.

```powershell
./tools/Test-MsiPackage.ps1 -Msi $msi -Portable $portable -Release $release -InstalledDirectory $directory -UpdatedReleaseRoot $updated
```

Windows Installer still owns the original product code, version and uninstall command. [Velopack 1.2.161](https://github.com/velopack/velopack/blob/92d6a1c91716729d449034df5c50307dcce39493/src/bins/src/windows/registry.rs) writes a numeric display version to Installed apps. The check compares the original helper and both shortcuts, verifies the new launcher, runtime and cached full package, and reads the exact version, revision and publish date from the updated files. It rejects unexpected files except an empty Velopack lock. A second update or a later launch can change the cache.

Reopen the player and compare Splash and About to the new build record. Check playback and saved preferences. Uninstall through the original entry, then confirm that the product registration, both shortcuts, installation folder and cached package are gone. Record [restart consent and offline recovery](Windows-release-review.md#public-update-verification) separately.

### Repair an MSI installation after an AppKit update

Use a separate disposable installation for this recovery case. Start from the verified state immediately after the [MSI update on Quit](#verify-an-appkit-update-on-a-fresh-msi-installation). Keep the player closed and both verified MSI and portable release pairs outside the test installation. This case changes the Windows Installer owner, so also keep the preceding uninstall test on the original owner.

1. Record the registered product version and the updated player build. Check the SHA-256 of `current\Unda22.Graphics.dll` against the newer portable release. Move only that test file to a private backup folder outside the installation.
2. Install the **newer** signed MSI on the same channel into the same directory. For a custom destination use `VELOPACK_INSTALLDIR`. Require exit code 0 and a single registered product with the newer MSI version.
3. Run `Test-MsiPackage.ps1` with the **newer** MSI, portable ZIP, release and `-InstalledDirectory`. Omit `-UpdatedReleaseRoot`. Both shortcuts, the complete file inventory and the restored DLL must match. Check its publisher, timestamp and digest against the backup.
4. Repeat the missing-file check with `current\unda22_player.dll` and the same newer MSI using [Windows Installer repair](https://learn.microsoft.com/en-us/windows/win32/msi/reinstallmode) with `/fomus`. Keep the original destination. Require exit code 0 and repeat the complete check.
5. Uninstall through the newer product. Confirm both product codes, shortcuts, registration, cached package and test installation are gone. Verify the listener settings digest is unchanged.

The package suite checks the pinned x64 layout for an unconditional [InstallFiles action](https://learn.microsoft.com/en-us/windows/win32/msi/installfiles-action), membership in the default feature and a distinct [file key path](https://learn.microsoft.com/en-us/windows/win32/msi/component-table) per component. It inspects altered copies without installing them. Record the Windows repair results separately.

### Verify an AppKit update on a fresh Setup installation

Use a fresh standard user profile with no existing copy of the channel. Keep both independently verified release directories outside the installation. Set `$source` and `$updated` to the earlier and later release roots containing `SHA256SUMS` and `files`. Set `$directory` to the installed folder. For a quiet test installation, [Setup supports a separate destination](https://docs.velopack.io/reference/cli/content/setup-windows) with `--silent --installto`.

1. Install the earlier signed Setup. Before starting the player, verify its per-user registration and files.

   ```powershell
   ./tools/Test-SetupPackage.ps1 -InstalledDirectory $directory -ReleaseRoot $source
   ```

2. Open the player and wait for the automatic update. Confirm that closing to the tray keeps playing the earlier build. Select **Quit**, wait for the helper to finish and confirm that the player stays closed. Run the second check before opening it again.

   ```powershell
   ./tools/Test-SetupPackage.ps1 -InstalledDirectory $directory -ReleaseRoot $source -UpdatedReleaseRoot $updated
   ```

3. Expect one Setup entry with the correct removal commands and two shortcuts to `current\Unda22.exe`. The original helper and package stay in place. Verify the new launcher, runtime and cached update against the later release. Compare the exact build and publish date with About and Splash after relaunch. Check playback and saved preferences.
4. Uninstall and confirm that the shortcuts, registration, installation directory and both cached packages are gone. Record [manual restart consent and recovery](Windows-release-review.md#public-update-verification) separately.

### Recover a missing audio adapter in Setup

Use a disposable installation on an unused channel under a standard Windows account. Never remove files from a listener's installation. Start with a fresh signed Setup and verify its inventory and shortcuts with `Test-SetupPackage.ps1` as above. Use the [signed installation](#signed-installation) paths for `$player` and `$record`. Quit the test player and make sure the updater is idle.

Move only `current\unda22_player.dll` to a private backup outside the test installation. Check its SHA-256 against `adapterHash` in the verified build record. The following opt-in test observes the missing file. It refuses an intact installation before launch and never moves installed files.

```powershell
$run = New-Item -ItemType Directory -Path "out/installed-tests/$([guid]::NewGuid().ToString('N'))"
dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=InstalledRecovery' `
   --environment "UNDA22_INSTALLED_PLAYER=$player" --environment "UNDA22_BUILD_RECORD=$record" `
   --logger 'trx;LogFileName=recovery.trx' --results-directory $run.FullName
if($LASTEXITCODE) { throw 'Installed recovery test failed.' }
Import-Module ./tools/Delivery.psm1 -Force
Assert-UndaTestRun -Path "$($run.FullName)/recovery.trx" -Minimum 1
```

Expect visible reinstall guidance, disabled playback and visual controls, working Settings and Quit, and enabled Activity log and support commands. The temporary profile must retain its volume and opt-outs. No playback or automatic update check should start.

Even if the test fails, quit the test copy and run the **same verified Setup** again. Require exit code 0, the original adapter digest, and a complete inventory and shortcut check before relaunching. Run `Category=Installed` with a separate results directory to verify both healthy launches. Keep both TRX files private. If repair fails, retain the backup and record the failure. Remove the disposable installation and verify that its registration, shortcuts and files are gone.

### Retain preferences across removal

Use a standard Windows test account with an unused channel and no AppKit data directory override. The opt-in `Reinstall` test writes to the channel's **ordinary profile**. It refuses to prepare an existing profile. Keep the desktop unlocked and close any player on that channel. Run once with MSI and separately with Setup on a fresh profile. Use the same verified version for both installations in each run.

Install the first copy. Record its Windows registration and resolve the desktop and Start menu shortcuts. Verify both targets in the actual installation folder. On Nightly 20261218 the MSI shortcuts opened the channel launcher and Setup shortcuts opened `current\Unda22.exe`. Confirm the installed path even if a folder was supplied to the installer.

Set `$player` and `$record` as in [Signed installation](#signed-installation). Run this block in PowerShell from the restored checkout.

```powershell
$run = New-Item -ItemType Directory -Path "out/installed-tests/$([guid]::NewGuid().ToString('N'))"
$channel = (Get-Content -LiteralPath $record -Raw | ConvertFrom-Json).release.Channel
$profileName = @{ dev = 'unda22-dev'; nightly = 'unda22-nightly'; stable = 'unda22' }[$channel]
if(!$profileName) { throw 'Unknown release channel.' }
$settings = Join-Path $env:LOCALAPPDATA "$profileName/settings.json"

function Test-UndaRetention([string]$step, [string]$expected) {
   dotnet test tests/Unda22.UiTests -c Release --no-restore --filter 'Category=Reinstall' `
      --environment "UNDA22_INSTALLED_PLAYER=$player" --environment "UNDA22_BUILD_RECORD=$record" `
      --environment "UNDA22_REINSTALL_PROFILE=$expected" `
      --logger "trx;LogFileName=$step.trx" --results-directory $run.FullName
   if($LASTEXITCODE) { throw "Retention check failed at $step." }
   Import-Module ./tools/Delivery.psm1 -Force
   Assert-UndaTestRun -Path "$($run.FullName)/$step.trx" -Minimum 1
}

Test-UndaRetention before new
$original = (Get-FileHash -LiteralPath $settings -Algorithm SHA256).Hash
```

The player starts at 17% with automatic checks disabled. The test changes volume to 26%, toggles the startup check on and off, disables the splash and quits. Uninstall this test copy. Wait for Windows to remove its registration and shortcuts and for any delayed cleanup to finish. Save the uninstaller result and run the following **before reinstalling**.

```powershell
if(Test-Path -LiteralPath $player) { throw 'The original player is still installed.' }
if((Get-FileHash -LiteralPath $settings -ErrorAction Stop).Hash -cne $original) {
   throw 'Uninstall changed the test profile.'
}
```

Reinstall from the same installer, verify registration and shortcuts again, then run `Test-UndaRetention after $original`. The test compares the settings digest before launch, checks the volume slider and splash opt-out, and requires a fresh log entry confirming that automatic checks stayed off. It quits without starting playback. Preserve both TRX files with the separate removal evidence. Two launches alone cannot establish that removal occurred. Remove the test installation and retire the test profile before the other installer rehearsal. Keep logs and settings private.

## Portable rehearsal

The [package test](../tools/Test-Package.ps1) accepts prerelease tags such as `v1.0.0-alpha.0.1` as version inputs. It creates no Git tag. It uses Velopack 1.2.161, Syft 1.54.1 and [the pinned WindowsSigning module](https://git.kof22.com/KofTwentyTwo/standards/src/commit/f896215ec96854b18883191759259fd9866ee9be/tools/WindowsSigning.psm1). Place the standards checkout beside Unda22 or pass the module path with `-SigningModule`. The script verifies the module digest before importing it. The archive gate and its fixtures build on [the Windows template](https://git.kof22.com/KofTwentyTwo/windows-app-template/src/commit/2c8816b187b3a9a540f28daea20e0b1b061e8c5b/build/Assert-PackageBytes.ps1).

The rehearsal records SHA-256 hashes for the existing Release player, compiled resources and project restore files. It runs the tagged restore, publish and package tests in a separate [SDK artifacts directory](https://learn.microsoft.com/en-us/dotnet/core/sdk/artifacts-output) beside the release folder. The `.build` directory stays outside the signing catalog and the transfers. The package inventory reads its own locked Windows x64 restore. The rehearsal fails if any monitored desktop file appears, disappears or changes. This preserves the link between a previous desktop test report and its player binaries.

Each packaged managed DLL must contain exactly one CodeView record with the expected symbol path under `/_/build/obj/`. This keeps the random staging path out of the binaries. Run `./tools/Test-Package.ps1 -Desktop -Hardware -Reproducible` to publish twice in separate directories using the same native build. The test compares all relative filenames and SHA-256 hashes under `app`. It keeps the full ownership and build records in the digest used for transfers. Run desktop and portable tests separately from the audio study because the CLI and player share the process name `Unda22`.

Run `./tools/Test-Package.ps1 -Offscreen -Reproducible` to rehearse with the player closed or while listening. A private WinUI host links the overlay source and reads the extracted player's assembly metadata. It uses the packaged Core, graphics and native audio libraries. Both rendered footers and the About channel must match the independent build record. Check all 24 scene captures under `captures` against the client and panel sizes in `identity.trx`. Each embedded panel must fit inside the client. The landscape and portrait full-window panels must match the client in both dimensions. Allow one physical pixel for rounding. A full-window capture checks composition without changing the display mode. Verify real full-screen transitions separately. The same run exercises Settings, dialog lifetime, missing graphics and missing audio libraries without opening another player. `-Desktop -Hardware` includes this check and separately launches the packaged player. Reserve that run for a free desktop. Check the installed app again after upgrading.

The [stage builder](../tools/New-PackageStage.ps1) records a SHA-256 digest over the application files, exact ownership manifest and source identity. The [packager](../tools/Complete-Package.ps1) verifies those inputs before running Velopack. A local rehearsal selects the same two generated helpers and Setup as the trusted packaging path. It records their unsigned hashes under `hooks`. No signing credential is needed. Velopack reports that the signing callbacks ran even in this mode. Those messages alone cannot demonstrate publisher trust.

The [package stage](../tools/New-PackageStage.ps1) stamps the UTC day of the application publish. Both reproducibility runs use the same date, even across midnight. [Version checks](../tools/Delivery.psm1) read the assembly attributes used by Splash and About without executing the player. The informational version must match the file version and Git revision. The player must have exactly one valid `UndaPublishDate` matching the requested day. The build record preserves this as `publishDate` in `yyyy-MM-dd` format. Check both screens against that record on a clean install and after an update. Changing a file timestamp or installing later must leave the date intact.

The [hook](../tools/Invoke-PackageHook.ps1) accepts only the generated updater, the execution stub for the selected product and the channel's Setup and MSI files in the new scratch directory. Velopack 1.2.161 quotes `{{file}}` itself. Test a title containing spaces when upgrading the tool. The test compares the hashes with Squirrel.exe and the execution stub in the full package, Update.exe and the branded launcher in the portable ZIP, and the final Setup and MSI files. A repeated hook, changed copy or missing receipt fails the run.

Syft scans the published runtime. Its intermediate `runtime.cdx.json` stays in the packaging workspace. The [inventory checks](../tools/PackageInventory.psm1) match native binaries to resolved Windows x64 packages by filename and SHA-256, including framework files absent from `Unda22.deps.json`. After Velopack runs, each document records the final download name, version and exactly one verified SHA-256 per download and archive entry, including helpers, translated resources, notices and empty markers. Setup also records the full package embedded inside it. The [MSI verifier](../tools/Test-MsiPackage.ps1) reads the Windows Installer database without running custom actions. It checks x64 per-user product metadata, the license, a single embedded cabinet, all destination paths and the SHA-256 of every file. It compares the cabinet to the independently verified portable build, replacing only the empty `.portable` marker with `.msi-installed`. It rejects a different prerelease even when the numeric app version matches. The local rehearsal damages private copies of the MSI to test version checks, upgrade detection, downgrade blocking and the interactive and quiet installation sequences.

[Windows Installer compares three version fields](https://learn.microsoft.com/en-us/windows/win32/msi/productversion). [Velopack's MSI version override](https://github.com/velopack/velopack.docs/blob/master/docs/packaging/installer.mdx) leaves the app, feed, and AppKit version intact. Each channel keeps its own UpgradeCode. Stable uses the release numbers up to `255.255.65535`. For dev, keep the major and minor numbers. Use patch 0–64 and one of `alpha`, `beta` or `rc` followed by `.0.1` through `.0.99` for previews or `.1` through `.199` for numbered releases. The third MSI field is 1000 times the patch plus 0, 300 or 600 for the phase, plus 100 for numbered releases, plus the sequence number. For example, `v1.0.0-alpha.0.10` produces `1.0.10.0`, and `v1.0.0-beta.1` produces `1.0.401.0`. Unsupported versions fail before signing.

Use a standard test account and a trusted build on Windows 11 x64. An existing PC is suitable. Keep the test installation separate from any installation you use. Disconnect the network, install the MSI and check the license, Start menu entry, offline launch and playback. Use a second channel to confirm separate install locations. Close the player, repair the installation, then verify settings and playback. Upgrade from an earlier MSI in the same channel, verify one removal entry and retained preferences, and confirm that the older MSI now refuses to install. Uninstall the test copy and repeat the installation silently using the same account. Reconnect for the signed AppKit update test. Confirm the updated version, preferences and one removal entry. Uninstall and reinstall offline and check the profile again. Record actual results separately from the database inspection.

The [schema check](../tools/Assert-InventorySchema.ps1) uses PowerShell's JSON Schema library. The first package run caches [three pinned public schemas](https://github.com/CycloneDX/specification/tree/0bd48c88d1b1877c7a3536252e06893850763190/schema) under `out/tools/cyclonedx`. It verifies all three hashes on each run and validates locally. The rehearsal also requires rejection of a malformed component. To recheck a local result, set `$run` to the directory printed at the end of the rehearsal and use the original checkout.

```powershell
Import-Module ./tools/Delivery.psm1 -Force
$receipt = Get-Content "$run/transfer.json" -Raw | ConvertFrom-Json
$release = Get-UndaRelease -Tag $receipt.tag
$files = @(Get-UndaEvidence -Release $release -Directory "$run/evidence" -Revision (git rev-parse HEAD))
./tools/Assert-InventorySchema.ps1 -Path $files.Where({ $_.Name -clike '*.cdx.json' }).FullName
Assert-UndaDownload -Directory "$run/download" -ChecksumFile "$run/UNSIGNED-SHA256SUMS"
```

The [local signing test](../tools/Test-LocalAttestation.ps1) downloads the hash-pinned [Cosign Windows binary](https://github.com/sigstore/cosign/releases/tag/v3.1.6) on a cold tool cache. It creates disposable keys outside the package tree. It signs the four inventory statements and one provenance statement, verifies all five offline and requires three failures for an unrelated key, replay as a hosted run and a damaged signature. It deletes the temporary keys on exit. The rehearsal public key stays next to the local result. The local builder identity and run ID zero cannot satisfy a protected publication. `UNSIGNED-SHA256SUMS` covers 17 files, including the five local proofs. The dev Windows binaries remain unsigned.

The package check requires the generated launchers, update helpers, portable marker and matching product metadata. It includes a [versioned listener guide](Windows-player.md) alongside the four package inventories, build record and third-party notices. Both package paths require the repository license and three identical metadata documents matching the expected identity, channel, version, architecture and executable. SignTool must verify a known signed SDK control. The local package must then fail the signing check specifically on an owned file independently reported as unsigned. An unavailable verifier or any unrelated error fails the rehearsal.

The [library check](../tools/WindowsTransfer.psm1) runs the full Core and software graphics suites against the extracted portable libraries in private test directories. The host records the SHA-256 of the loaded Core assembly, native audio player and engine, plus the graphics assembly for the shader tests. It opens the engine at zero gain without starting a stream. Compare the `ReportsLoadedLibraries` results in `update.trx` and `Graphics.trx` with the files under `portable/current`. The verifier checks each result against test discovery in the original test build. Each discovered case must pass exactly once. Both suites compare their libraries to the same SHA-256 values from the original application transfer before and after running. These tests cover the packaged libraries. Use the separate desktop tests for the launcher and windows.

The [public update tests](../tests/Unda22.Core.Tests/UpdateFeedTests.cs) normally run against small in-memory installations and release listings. The package check repeats the development update case with `UNDA22_TEST_PACKAGE` pointing at the newly verified run. It exposes the actual seventeen files through a simulated Gitea listing, constructs the eighteenth attachment from their checksums and streams Setup through the same client. The test hashes Setup, extracts its embedded package, checks the metadata copies and package digest, and requires Windows to reject the unsigned installer. A second case runs that Setup through the installed update path with a simulated publisher and updater. The first launch callback fails. The retry must ask for both decisions again, recheck Setup and reuse the exact full package while the first copy is read-locked. Check that no temporary files remain. The delivery gate requires both named test results in `update.trx`, each with the same release version and SHA-256 values for Setup and the full package. Neither case runs the installer or updater.

The [installed update suite](../tests/Unda22.Core.Tests/InstalledUpdatesTests.cs) substitutes a test publisher and launch recorder at the two Windows boundaries. Separate Windows tests check a real signed runtime, changed bytes and an unsigned file. The anonymous HTTP fixtures reject authorization headers and cookies. With `-Offscreen`, sixteen [UI scenarios](../tests/Unda22.UiTests/UpdatePromptTests.cs) exercise the production dialog in an isolated WinUI executable. They cover enabling, disabling and cancelling automatic checks, manual cancellation, a package conflict, an unavailable update, a sanitized unexpected exception, current version, download refusal, interruption, player-initiated cancellation, restart refusal, restart consent and failure to start the updater. Two cases start with a verified automatic download. The dialog asks only about restarting and explains that Later keeps installation on Quit. The player and portable launch tests also require the action to be absent in unverified builds. The dialog host ships only in the test workspace.

The [compact consent test](../tests/Unda22.PromptHost/MainWindow.Consent.cs) uses a long Nightly version at 340 × 360. Review the `update-download`, `update-restart` and `update-prepared` images with suffixes `-compact`, `-large` and `-end`. Require the full version, readable action labels, keyboard access to the final sentence at double text size and a working **Later** choice. Repeat with real Windows text scaling and Narrator on the test machines. Verify the [actual installation and restart](Windows-release-review.md#public-update-verification) separately.

The [shutdown test](../tests/Unda22.PromptHost/MainWindow.Shutdown.cs) checks the [Settings and tray menus](../tests/Unda22.PromptHost/MainWindow.UpdateMenus.cs) with a prepared Nightly update. Both must offer the same version, keep it after **Later** and clear it when the offer is withdrawn. Check the accessible description and tooltip on **Quit**. Both should explain that quitting installs the update without reopening the player.

The test opens both menus on a private anchor. At 340 × 360, focus the last item, dismiss the menu and reopen it with a Nightly update waiting. The first focused item must be visible again. Double the menu text in the same window and repeat Settings at 540 × 720. Each focused command must scroll fully into view with its accessible name matching the label. Dismissal must return focus to the anchor.

When collecting screenshots, inspect the menu directly in `settings-compact`, `tray-compact`, `settings-ready`, `settings-ready-large`, `tray-ready-large` and `settings-large`. Each set has an opening image, an `-update` image showing the update action and an `-end` image showing the last command. Check that the version wraps without losing digits. Repeat on the actual notification icon and Settings button with Windows text scaling, contrast themes and Narrator.

The test sends a Windows close message to an offscreen player. Ordinary close must leave playback and the update check running. After **Later**, the test holds the final check open. **Quit** must hide the player, release playback, disable media controls and save the volume before that check finishes. Repeated Quit and close requests must preserve the pending handoff. A separate case quits during a download and requires immediate cancellation. This test uses a sample audio output, a tray substitute and a controlled check. Verify the real tray icon, audible stop and installed version in the signed rehearsal.

Inspect **Activity log** during a signed rehearsal. Each completed check should report its outcome. A background network failure is a warning. **Errors only** should show failed manual checks, rejected updates and failed updater launches on both paths. Confirm that cancellation, choosing Later and a successful retry stay out of that view. Check the full log for the two manual consent decisions or the automatic wait for Quit, followed by the handoff to the updater. Repeat the [signed upgrade matrix](Windows-release-review.md#public-update-verification) for MSI and Setup. An accepted handoff does not prove installation. Verify the installed version after restart. Update entries should omit paths, credentials, URLs and exception text.

In the trusted release job, preserve the original per-file catalog before signing. After packing and signing Setup and the MSI, run `./tools/Test-SignedPackage.ps1 -Run $run -Tag $tag -ExpectedSubject $publisher`. Supply the complete publisher subject from trusted configuration. The [signature check](../tools/Test-SignedPackage.ps1) requires six owned files and an unchanged third-party inventory, verifies the timestamped signatures and SHA-256 digests, compares Setup with the full package and verifies the packaged binaries including the branded portable launcher. Verification requires the English Windows SDK SignTool output. A negative rehearsal does not prove a valid publisher chain.

The Windows shell checks compare the default icon Windows extracts from Setup, the launcher and the player against the [eclipse icon](../src/Unda22/Assets/Brand/app.ico) at 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixels. Both runtime archives must preserve the repository ICO and SVG. The update package's `setup.ico` and the MSI icon stream must match the original ICO. Check that the desktop shortcut, Start menu shortcut and Installed apps icon all point to the correct channel launcher. The local rehearsal rejects damaged copies of these MSI entries without installing them.

Each fresh rehearsal has an `app` folder, `artifacts`, extracted `portable`, local evidence and unsigned checksums under `out/packages`. Keep the entire portable tree together. Start the launcher in its root. One test starts the branded launcher from the ZIP root, attaches only to the exact extracted player, checks startup silence and the selected profile, and observes both exit codes. It saves a volume change in an isolated profile and checks that neither of the other two channels receives any files. The launcher test refuses to start if another player on its channel is open. The full desktop suite requires all players to be closed. The detailed playback and missing-dependency tests start `current/Unda22.exe` directly. Deleting the extracted folder removes this portable copy. An installed build uses the per-user Velopack uninstaller in Windows Settings. Settings and logs live separately. Preserve them across removal unless a clean reset is wanted.

| Channel | Package | Profile | Test override |
| --- | --- | --- | --- |
| Dev | `Unda22.dev` | `%LOCALAPPDATA%\unda22-dev` | `UNDA22_DEV_DATA_DIR` |
| Nightly | `Unda22.nightly` | `%LOCALAPPDATA%\unda22-nightly` | `UNDA22_NIGHTLY_DATA_DIR` |
| Stable | `Unda22` | `%LOCALAPPDATA%\unda22` | `UNDA22_DATA_DIR` |

An installed and portable copy on the same channel share a profile and single-instance event by default. Use a separate Windows test account for parallel install or upgrade trials. Do not distribute local signing catalogs or staging manifests. They contain local paths. The unsigned rehearsal has no update permission. See [the delivery plan](Windows-delivery.md) for signed publication, installation, rollback and the release decision.
