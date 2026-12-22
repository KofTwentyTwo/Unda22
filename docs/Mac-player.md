# Unda22 on Apple silicon

The native Mac preview runs on Apple silicon with macOS 14 or later. It uses the same Blue Hour engine and mode changes as Windows 1.1.

**Invited testers** can open their Apple invitation on the Mac and install Unda22 through TestFlight once their group has access. TestFlight handles updates. There’s no public Mac download yet. Follow [#205](https://git.kof22.com/KofTwentyTwo/Unda22/issues/205) for release progress.

## Run locally

To build from source, use Swift 6 on an Apple silicon Mac.

From the repository root, run the following commands.

~~~sh
swift test
swift run Unda22Mac
~~~

The player starts paused. Check your selected output before pressing Play. Keep the music running from the menu bar when you close the player window. After an output change, check the volume before resuming.

To assemble a development bundle, run `bash tools/mac-package.sh build`. It prints the new path under `out`. This bundle has a separate preview identifier. It carries no Developer ID signature or notarization. To verify a separately signed distribution, use `bash tools/mac-package.sh verify /absolute/path/Unda22.app TEAM_ID`.

## Build the Mac App Store target

Open `apple/Unda22.xcodeproj` for a sandboxed Apple silicon build. The Mac and mobile projects share the identifier and version in [Version.xcconfig](../apple/Store/Version.xcconfig). Set the signing team locally. The Mac target builds the original mobile artwork into an icon, embeds the privacy manifest and license, and links both local Swift package products. The separate development bundle above keeps its own preferences.

To check the Release build locally without a distribution certificate, run this from the repository root.

~~~sh
xcodebuild -project apple/Unda22.xcodeproj -scheme Unda22 -configuration Release \
  -destination 'generic/platform=macOS' -derivedDataPath out/mac-store \
  CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY=- build
~~~

For TestFlight, archive for macOS and choose App Store Connect distribution in Xcode. Verify the exported app's sandbox, hardened runtime, signature, version, icon, shader and matching debug symbols. Confirm the platform and unused build number in App Store Connect before uploading. The Developer ID verification command above applies only to direct distribution.

Use a private build directory and a process-local `umask 022` for the Mac archive and export. Inspect the installer file list for resources readable only by root and run Apple validation on the final package. Use the [shared listing and review notes](Apple-listing.md) for both platforms.

## Compare the three players

Run the same steps on Windows, Mac, iPhone and iPad. Record the build, selected source rate, actual output, expected result and observed behavior. Use a fixed seed only in tests. Normal playback should vary on each launch.

| Check | Expected result |
| --- | --- |
| Offline launch | Start paused with Flow and the eclipse. A new profile starts at 20%. Stored volume and the selected visual survive restart. |
| Listening modes | Switch to Deep Focus, Less melody and Flow without restarting. The current mode follows audible output, including after pause. |
| Directions | Queue and cancel Stay here. Hold a phrase, change mode twice and release. Only the final choice takes effect. Move on gives the same eight-bar reply duration. |
| Feedback | Compare the elapsed clock and Now and Next with the audio. Open the listening guide and confirm it keeps the selected passage. |
| Graphics | Switch among Blue Hour, Hi-Fi Spectrum, Stereo VU and Off. Resize or rotate, expand and return. Changing volume must leave pre-volume meters unchanged. |
| Quality | Test both 48 and 96 kHz sources. Mute, relaunch and unmute. Verify the remembered level and output format. |
| Background | Use the tray, menu bar or Lock Screen. Confirm pause, resume, device removal, sleep and wake preserve the correct playback state. |
| Accessibility | Check keyboard or assistive control, screen reader names, larger type, contrast, Reduce Motion and narrow windows. |
| Support | Check the startup screen, About, credits, help and activity log. Copy only filtered entries. Confirm playback works without network access. |
| Updates | Verify the correct channel and retained preferences on upgrade. TestFlight manages previews on iPhone, iPad and Mac. The local Mac preview requires manual replacement. |

These are acceptance criteria. Physical listening, route changes and signed upgrades require separate evidence. Use [the mobile test matrix](../mobile/README.md) for interruptions and device-specific checks.

## Mac visual controls

At 954 × 544 points and again with all four actions in one row, check that
the Visuals icon and title are centered together like Settings. Start playback,
open Visuals and let the elapsed time advance at least five seconds before
moving the pointer to Stereo VU. The choices should stay visible in one list
with the current scene checked. Select Stereo VU, reopen the list and verify
its checkmark. Repeat in full screen, switch to Hi-Fi Spectrum and press
Escape. The player should keep that scene and its elapsed time.

## Automated comparisons

The fast CTest suite runs `apple.bridge` and `apple.player` against the actual engine library. The first checks stereo samples, cues and direction boundaries at both rates. The second exercises the mobile buffer, all three modes, Release and Move on, and the adaptive layout. Swift tests cover the Metal pipeline, listening state, gain restoration and output timing.
