# Unda22 for iPhone and iPad

The invitation-only preview requires iOS 17 or later on iPhone and iPadOS 17 or later on iPad. Once your group has access, open your Apple invitation and install Unda22 through TestFlight on each device you want to use. Music plays offline.

## One app, two layouts

On iPhone, Play stays above the home indicator while you scroll the player. Turn the phone sideways to put visuals beside the controls when there is room. On iPad, wide windows reserve a control column and give the rest of the width to the eclipse or meters. Narrow windows and accessibility text sizes stack the content. Both use the same running audio session.

With an iPad keyboard, use Command-P for Play or Pause, Shift-Command-H for Stay here or Release, and Command-Right for Move on. Check the commands with a hardware keyboard and VoiceOver. Verify the pointer, rotate while holding a phrase, resize with the visual open, and exit full screen in a different orientation. Check both meters, the eclipse and visuals off. The timer and audio must continue without a restart.

In the 1.2 preview, Command-U toggles mute with a hardware keyboard. A successful music request clears an earlier request error. If the audio output has changed, check the new route and volume before pressing Play.

## Build and short checks

Use Xcode with Swift 6 and the iOS SDK. The repository root must contain the Package.swift, apple/Bridge and apple/Eclipse files from this same revision. Open mobile/Unda22.xcodeproj. It links the local UndaApple and UndaEclipse products. The shader is bundled as Eclipse.metal.txt. Run from the repository root.

```sh
mkdir -p out
c++ -std=c++20 -O2 -Wall -Wextra -Werror -Iinclude -Iapple/Bridge/include \
  -DMOBILE_SHARED_BRIDGE mobile/Tests.cpp apple/Bridge/Bridge.cpp src/engine/engine.cpp \
  -o out/mobile-tests
out/mobile-tests
xcodebuild -project mobile/Unda22.xcodeproj -scheme Unda22 -configuration Debug \
  -destination 'generic/platform=iOS Simulator' CODE_SIGNING_ALLOWED=NO build
```

For a Windows developer shell without the Apple package, use the test-only adapter against the real engine. Assertions must be enabled.

```powershell
New-Item -ItemType Directory -Force out | Out-Null
cl /std:c++20 /O2 /EHsc /W4 /WX /DUNDA22_BUILD_DLL /Iinclude mobile/Tests.cpp src/engine/engine.cpp /Foout/ /Fe:out/mobile.exe
./out/mobile.exe
```

The focus checks use seed 22 at 48 and 96 kHz. The app creates a fresh seed on launch. A serial worker owns synthesis and commands. An 8,192-frame stereo buffer separates rendering from the device callback. Pause preserves queued audio and engine state. The display reads consumed frames. Lock and visibility changes only control presentation. A lost or changed output requires explicit Play. An interrupted session can resume only with system permission, the same output and no intervening pause.

Flow is the default. Build 4 requires Flow, Deep Focus and Less melody in the linked Apple bridge. While held, the latest mode waits for Release or Move on. The shared engine chooses the downbeat. The app has no recorder, file export, Studio, model runtime, account, analytics or network requirement.

## TestFlight listening check

Start with **Flow**. When you hear the lead answering the bass, select **Less melody**. Listen for the shorter reply after the next downbeat. Switch back to Flow, then compare **Deep Focus**. The pulse should continue without a restart.

Tap **Stay here**, choose another mode, then change your mind and select a different one. The last choice should take effect when you release the hold or move on. Try pausing before the change lands. Check that the DJ notes and visual follow what you hear after resuming.

On iPhone, lock the screen and try the playback controls. On iPad, narrow the window while a visual is running, then restore it. Report any clipped controls, unexpected silence or loss of position with the build number, device, OS version, output route and steps to reproduce.

## Physical acceptance record

Make a separate copy of this table for each tested revision. Record the OS build, device model, battery health, power mode, brightness, route, volume, start and end charge, duration and Instruments trace link. Use comparable conditions on both devices. A simulator build cannot establish these results.

| Check | iPhone | iPad |
| --- | --- | --- |
| Signed clean install, airplane mode before first launch, audible Play and upgrade from prior build | Pending | Pending |
| Lock, switch apps, unlock, Now Playing, headset and Control Center Play, Pause and toggle | Pending | Pending |
| Call ending with and without resume permission, Pause during call, disconnected headphones during call | Pending | Pending |
| Wired removal, Bluetooth connect and loss, output format change, media service reset, explicit restart | Pending | Pending |
| Stay here, queue two modes, Release and Move on, compare audible boundaries with desktop | Pending | Pending |
| VoiceOver labels, focus order, selected mode, largest Dynamic Type, rotation and narrow split view | Pending | Pending |
| Metal trace with eclipse visible, scrolled away, disabled, locked and Reduce Motion enabled | Pending | Pending |
| Sustained offline runs with and without visuals, interruptions, peak resident memory, battery delta and thermal state | Pending | Pending |

Use Instruments for memory, energy and Metal submissions. Check for zero hidden draws and no interruption to audio. On stop, filter the device log for `Unda22 underruns` and record cumulative empty or short reads, render faults and thermal state. Compare with system audio diagnostics and record audible gaps separately. Have a listener document actual listening observations.

## Distribution gates

Keep [Mac release #205](https://git.kof22.com/KofTwentyTwo/Unda22/issues/205), [feasibility #81](https://git.kof22.com/KofTwentyTwo/Unda22/issues/81), [playback #206](https://git.kof22.com/KofTwentyTwo/Unda22/issues/206), [touch #207](https://git.kof22.com/KofTwentyTwo/Unda22/issues/207) and [release #208](https://git.kof22.com/KofTwentyTwo/Unda22/issues/208) in that acceptance order.

The [shared version configuration](../apple/Store/Version.xcconfig) supplies the bundle ID, marketing version and build number for both Xcode projects. Use the existing Unda22 record for iPhone, iPad and Mac. See the [listing and review notes](../docs/Apple-listing.md). Before distribution, the maintainer must confirm the identifier, signing team, icons, version, provisioning and audio background declaration. Inspect the signed archive and privacy report, confirm no tracking, data collection or additional required-reason APIs, and reconcile the manifest with App Store disclosures. Confirm only the two Apple products and offline resources are included. Validate installation, upgrade, support contact, review notes and accessibility disclosures. Attach the signed archive verification, limitations, device matrix and eventual release URL to #208. No public release link exists yet. Use [project issues](https://git.kof22.com/KofTwentyTwo/Unda22/issues) for engineering reports and follow [security reporting](../SECURITY.md) for private issues.
