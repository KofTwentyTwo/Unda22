# Unda22 on Apple silicon

This feasibility build covers [#79](https://git.kof22.com/KofTwentyTwo/Unda22/issues/79) and [#203](https://git.kof22.com/KofTwentyTwo/Unda22/issues/203) through [#205](https://git.kof22.com/KofTwentyTwo/Unda22/issues/205). Windows 1.1 acceptance and each Mac predecessor still gate release. Keep the prototype local.

## Build and listen

Target Apple silicon with macOS 14 or later and a Swift 6 toolchain. The shared libraries also target iOS 17 or later. These are proposed deployment floors. Test the oldest and newest intended OS before promising support.

From the repository root, run the following on the Mac.

```sh
swift build
swift test
bash tools/mac-package.sh build
```

The last command prints a new development bundle path under `out`. Keep the build directory separate from installed versions. For an interactive trial use `swift run Unda22Mac` or `swift run Unda22Mac --48k`. Default source is 96 kHz. Both use seed 22 and start paused at 40% volume. Select a safe output and start quietly.

Press Space to play or pause. Use Shift-Command-H for Stay here or Release and Shift-Command-M for Move on. Close the window and use the moon in the menu bar to reopen it, adjust volume or quit. Disable Eclipse to remove the Metal view. On output changes, sleep or wake, check the new route and level before pressing Play. If the device is unavailable, select an output and retry. Report OS, Mac model, output, sample rates, seed, elapsed position, observed callback gaps and reproduction steps on the appropriate ticket.

## Shared package

Link the local Swift package products `UndaApple` and `UndaEclipse`. The [C interface](../apple/Bridge/include/UndaApple.h) uses the platform C calling convention and links the same engine sources statically. Creation negotiates the engine ABI. Serialize each opaque handle on one producer and destroy it once after stopping production. Events and forecasts describe the end of the most recently rendered packet. Associate them with that packet before rendering more. Keep audio devices, session interruptions and UI policy in the host.

| Request | Value | Behavior |
| --- | --- | --- |
| Stay here | 1 | Hold the current passage |
| Release | 2 | Resume progression |
| Move on | 3 | Request a musical transition |
| Flow | 4 | Restore the default arrangement |
| Deep Focus | 5 | Request the quieter arrangement |
| Less melody | 6 | Reduce lead activity |

Check `ua_supports` first. The 1.0 engine exposes 1–3. The Mac holds the latest mode request until Release or Move on. The engine chooses the first affected source frame. The SwiftUI picker reflects the request, which can precede the audible change.

Core Audio runs through AVAudioEngine. The player schedules ten 25 ms stereo packets ahead of the mixer. The mixer converts from the source clock to the device format. Only played-back completions advance the visual clock. A graph reset discards stale callbacks and requeues unconfirmed buffers. This can repeat part of a packet or additional unconfirmed audio if callbacks were delayed. Default-device and graph notifications pause conservatively even for changes between speakers. Verify the physical headphone transition before relying on this protection. A callback gap over 250 ms is diagnostic evidence. Measure actual underruns separately with Instruments.

Use `Motion.advance` with exclusive source-frame ends. The shader uses a full-screen triangle, `eclipseVertex` and `eclipseFragment`. Buffer zero contains nine consecutive floats from `Motion.uniforms` in drawable pixels. The app uses a bundled copy of the Metal source and compiles it locally. Renderer failure leaves playback independent.

## Reproducible comparison

Build the probe on macOS with the same engine revision as the Windows reference.

```sh
mkdir -p out
clang++ -std=c++20 -O2 -Iinclude -Iapple/Bridge/include src/engine/engine.cpp apple/Bridge/Bridge.cpp tests/apple_tests.cpp -o out/apple-probe
out/apple-probe > out/reference.txt
grep peak out/reference.txt
grep -v peak out/reference.txt | shasum -a 256
```

Windows MSVC x64 at `cacc542`, seed 22, one second per rate, produced the following measurements. The probe compares every sample against a second direct engine session, then prints packed events and forecasts at each 512-frame endpoint and the final short block. The SHA-256 of those rows with LF endings is `39c0cef8b46224bf970ea5d895e82867c639156e67245eac9aa22a9bd0d93891`. Investigate any event or boundary difference. Record level deltas and compare by ear before acceptance.

| Source | Absolute peak | Stereo RMS | First hold frame |
| --- | --- | --- | --- |
| 48 kHz | 0.5992197 | 0.1286630 | 96000 |
| 96 kHz | 0.5932567 | 0.1288604 | 192000 |

## Acceptance and delivery

1. Capture both source rates on built-in audio, headphones and a USB interface at 44.1 and 48 kHz where available. Compare audible attacks, pause, switching, unplug, sleep and wake. Check that no sound escapes to speakers on removal. Record gaps, power, memory and device latency while compiling and during a supervised coding session.
2. Compare the Windows and Mac eclipse at 0.5, 2 and 8 seconds with matching dimensions and seed. Inspect the rim, pluck, bass wake and reflection. Test Retina, an external monitor, disconnect, hidden window, Off and Reduce Motion. Verify media keys, keyboard traversal and VoiceOver with the window closed and open.
3. Reserve an estimated two to four engineer-days for device and visual validation, two to three for Developer ID, hardened runtime, notarization and packaging, and one to two for upgrade and rollback trials. These planning estimates exclude fixes, certificate provisioning and the full listening session.
4. Before distribution, replace development bundle metadata with the approved identity and versions. Have the maintainer sign, notarize and staple the app. Run `bash tools/mac-package.sh verify /absolute/Unda22.app TEAM_ID` on that copy. Record the executable digest and separately hash the final distribution archive with `shasum -a 256`.
5. On a clean Mac verify Gatekeeper, copy to Applications, disconnect networking and launch. Quit before replacing the app with a verified newer bundle. Keep the previous verified bundle for rollback and repeat the offline launch after restoring it. No update service is required. Attach the tested revision, system details, checksums and findings to #205 before deciding whether to ship.
