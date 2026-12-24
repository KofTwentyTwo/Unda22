# Studio and sessions · 2.0 development

The [roadmap review](https://git.kof22.com/KofTwentyTwo/Unda22/pulls/210) and [board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) govern release order. This branch is for review. Keep the Windows 1.1 and Apple predecessors in place.

## Listen on Windows

Play starts silently prepared music on the current output. Closing to the tray keeps playback going. After Quit or a crash, Play resumes at the beginning of the last saved bar. **Settings → New Journey** asks before replacing that session. It keeps the requested sound and volume, selects a new seed, removes the time limit and waits for Play.

Open **Settings → Studio**. Recall a sound, adjust sliders with the arrow keys and select **Apply**. Stay here holds edits until release or Move on. **Undo** restores the previous request while the panel is open. **Reset** sets the draft to Blue Hour. Choose **Save copy** with a new name to duplicate any sound. Update and Remove affect only a selected personal variation. Saving a sound never starts playback.

**Endless** is the default. Choose 25, 45, 60, 90 or 120 minutes or enter a total of 1–240 whole minutes. A new deadline needs six seconds of lead time. Only submitted music counts. A pause or lost route stops the clock after the pause ramp. The opening grows over 15%, the middle lasts to 70%, the build peaks at 90%, then lead and pluck withdraw before a four-second fade. A held groove still resolves. **Continue** removes the deadline. On Windows the output applies the final fade as it consumes audio. Continuing reverses the fade from the last submitted level, including when the next notes are already buffered. At the deadline playback pauses. Extend the time or choose a fresh journey.

## Sound contract

The [#48 contract](https://git.kof22.com/KofTwentyTwo/Unda22/issues/48#issuecomment-20359) uses whole numbers from 0 to 100. Each defaults to 50. The following order runs from the least significant byte to the most significant byte of a 64-bit tone. Changes never set tempo, gain, visuals or limiter thresholds.

| Field | What to listen for as it rises |
| --- | --- |
| energy | More emphatic pulse and a stronger lead |
| melody | Fewer rests in the answering line |
| warmth | Plucks move into a lower register |
| depth | A wider gap below the upper chord |
| complexity | Extra offbeat accents |
| evolution | Different turns on later bars |
| emotion | Higher answers and brighter bass movement |
| familiarity | A repeating chord outline |

Call the [engine API](../include/unda22/engine.h) on the sole render owner. Validate a complete candidate before submitting it. The Windows host uses [the player API](../include/unda22/player.h) and reports changes after submission. An end frame of zero removes the timer. The [SwiftUI panel](../src/macOS/Studio/StudioPanel.swift) takes a per-profile library URL, status and host closures. The Mac host must forward validated intent, handle the submitted frame limit, provide silent recovery and implement New Journey before shipping.

| Sound | Listening target |
| --- | --- |
| Blue Hour | Original melodic arc and unmodified score |
| Midnight Protocol | Offbeats around a sparse lead and darker bass movement |
| Solar Drift | Higher chord answers and longer spaces between plucks |
| Deep Work | Repeated outlines with little foreground activity |
| Afterglow | Lower plucks under soft returning phrases |
| Momentum | Strong pulse and dense offbeats |
| Event Horizon | Low chords and changing answers |
| Zero Gravity | Light pulse and isolated notes |

These are design targets pending blind comparisons. All sounds share the same bounds. The [catalog](../src/Unda22.Core/StudioPreset.cs) fixes the initial values.

## Local recovery

The existing edition profile supplies volume and quality on first use. The Studio subdirectory holds separate journey.json and variations.json files. Each write flushes a sibling temporary file before replacement. A partial temporary file is ignored. The host saves on bar changes, Studio submissions and exit, outside the audio callback. A checkpoint holds seed, gain, bar, accepted directions, pending direction, active and requested settings, and total duration. Replay reconstructs theme memory without replaying samples. Reverb and oscillator tails start clean.

Version 1 permits up to 24 hours of score history, 4,096 directions and 128 variations of 1–48 characters. Each file is limited to 128 KiB. A variation contains version, name and tone only. The eight lower-case fields are required. Incompatible or missing fields fail closed. Back up incompatible files with the application closed. Move variations.json aside to start a new library. Choose New Journey to replace an unreadable session. Existing settings and built-ins survive either operation.

## Manual Studio checkpoint · #51

- [ ] Verify #36, #46 and #47 together on both desktops and confirm #208 before release of #38. Repeat default Play, pause, held edits, Move on, output loss, suspend, quitting and crash recovery at both rates.
- [ ] Compare uninterrupted and recovered score traces, gain and pending controls. Test a changed device and discarded session. Verify migration from each supported installer and recovery from malformed or stale local content.
- [ ] Cover every duration, shortening, extension in the final phrase, held resolution and continuation. Audition the shortest and longest cases. Check submitted positions and stop behavior under load.
- [ ] Render two fresh seeds per built-in and a saved variation. Match levels, conceal names and artwork and conduct the 30-minute coding comparison. Log identity, development, transitions, fatigue and return choice. Attach findings to #49 and #51.
- [ ] Measure peaks, continuity, resource use and routing at control extremes. Check keyboard, accessibility, compact windows and the one-click Player path without Studio. Verify signed offline upgrade, rollback and visual checks on Windows and macOS.

## Desktop release decision · #55

- [ ] Carry forward #39 and #51 evidence. Record the #222 research decisions, unchanged defaults, optional choices and deferrals. No frequency benefit is assumed.
- [ ] Compare #52–54 requests against the same manual tasks. Record correctness, response time, editing burden, cancellation, undo and ambiguous input. Defer release if direct controls remain easier.
- [ ] Compare #102 wording with #94. Measure accuracy, latency, fallback and unchanged playback on both packages.
- [ ] Trace first disconnected use, including loopback, processes and Quit on clean machines. Verify model digests, notices, removal and upgrade with no unexpected downloads.
- [ ] Measure active audio and eclipse during builds on an 8 GB CPU-only Windows laptop and Apple silicon. Record pressure, power and failure behavior with unavailable weights, initialization errors, cancellation and inference failures. Any fatal inference crash blocks release.
- [ ] Attach shipping audio, visual, distribution, upgrade and recovery evidence, privacy trace and usability decision. Leave approval, publication, checksums and milestone closure to the maintainer.
