# Studio palette 1

This is an internal C++ audition path for [#46](https://git.kof22.com/KofTwentyTwo/Unda22/issues/46) and [#47](https://git.kof22.com/KofTwentyTwo/Unda22/issues/47). The shipped player still renders Blue Hour content 2. The palette uses original synthesis from this repository under its MIT license. There are no recordings, samples, external assets or network calls.

## Control boundary

The conductor calls `Performance<Scale>::studio(StudioTone)` on the render owner at an accepted phrase boundary. [#48](https://git.kof22.com/KofTwentyTwo/Unda22/issues/48) owns scheduling, Stay here and host validation. Pass a complete snapshot in this order. Energy, melody, warmth, depth, complexity, evolution, emotion and familiarity are integers from 0 to 100. One invalid value returns false and leaves the previous target and ramp intact. All 50 selects Flow.

Continuous controls interpolate from the current value for 100 ms, including a return to Flow. Kick tuning and the arpeggio pattern latch on new attacks. Voices keep phase. Melody scales the foreground from 0.45 to 1.55. Warmth moves the two low-pass stages and bends the layered bass with a cubic. Energy also controls pad ducking. Depth varies width and the existing stereo delay and room returns. Evolution moves the filter and returns in opposite directions over a 16-second triangle, with zero motion at 50. Delay feedback, room decay, peak detector and ceiling stay fixed. Existing tails decay through bypass. A new session starts with empty buffers and the existing master fade. The host must fade out or crossfade before replacing a running sample rate.

## Instrument choices

| Family | Lower and upper alternatives | Range and release |
| --- | --- | --- |
| Kick | Energy blends the 50 Hz body toward 46 or 55 Hz | Mono, one beat, body fades by 400 ms |
| Bass | Energy thins or strengthens detuned upper partials | One gliding root, MIDI 28–38, gated before each beat |
| Pluck | Familiarity blends glass or rounded keys | Written notes through E6, two-pole decay |
| Pad | Depth blends keys or glass and adjusts spread | Five chord tones, common pitches sustain across changes |
| Lead | Emotion blends keys or reed | Written notes through E6, slower attack and longer decay than pluck |
| Arpeggio | Complexity selects sparse descending or quicker ascending answers | Chord outline on vacant odd sixteenths only, 12 independent pluck slots |
| Percussion | Complexity softens or emphasizes the metallic edge | One clap, hat and tick each, tapered before reuse |
| Atmosphere | Emotion selects darker or lighter stereo filtered noise | Two fixed noise streams, continuous under the pad, silent at neutral |

The pad, lead and pluck share 48 slots. A full pool drops new attacks. Pluck and lead slots release below the existing amplitude floor. The arpeggio and atmosphere disappear at their neutral settings. The extra three 4,097-point tables and two kick variants per rate use about 330 KiB combined across both rates. All tables are built outside rendering. There is no dynamic allocation in the sample loop.

## Reproduce the review

Build the Windows Release preset and run `ctest --preset windows-x64 -R '^engine[.]palette$' -V`. The fixture checks seed 46 at both rates, compares split packets under automation, reverses a ramp midway and measures the three added tables at 1,310 Hz. The spectral residual measures oscillator images only. It cannot establish full-mix alias rejection.

Run `palette_tests.exe --capture` in an empty directory. The 48 kHz files contain interleaved float32 samples. The two-second stereo files are `flow.f32`, `minimum_patch.f32` and `maximum_patch.f32`. Each one-second `*_stems.f32` frame contains eight stereo pairs in table order. Compare levels before auditioning. The dry stems use a common test pitch and pattern. The mixes use the actual score.

| Snapshot | Sparse bar 0 | Dense bar 270 | Dense 48 kHz integrated loudness |
| --- | --- | --- | --- |
| All 50 | Tested | Tested | −14.7 LUFS |
| All 0 | Tested | Tested | −15.3 LUFS |
| All 100 | Tested | Tested | −12.9 LUFS |

These are zero-based bars starting with a fresh master. FFmpeg ebur128 measured the two-second captures. For a matched comparison attenuate Flow by 0.6 dB and the upper extreme by 2.4 dB. Across both rates the maximum sample peak was 0.6182 and the lowest stereo correlation was 0.804. The slowest two-second probe in one local Release capture ran in 0.140 seconds including measurement. This is a short timing sample, not a callback deadline guarantee.

No combination has listening approval. Follow the [Blue Hour study](Blue-Hour.md) for the listening decision. Keep #208, cross-platform performance, live rate handoff, full preset sweeps and desktop verification open. Do not replace the release master from these fixtures.
