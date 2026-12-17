# Unda22 issue index

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [All issues](https://git.kof22.com/KofTwentyTwo/Unda22/issues?state=all) · [Milestones](https://git.kof22.com/KofTwentyTwo/Unda22/milestones) · [Release roadmap](Unda22-roadmap.md) · [Windows delivery plan](Windows-delivery.md)

Each numbered milestone has one release checklist. Open it for the listener stories, then use the tables below to see the prerequisites for each feature. Gitea holds the current scope, dependencies, acceptance checklists and evidence. The [product design](Unda22-design.md) explains the musical and technical choices.

## Release checklists

| Windows release | What listeners can do | Review |
| --- | --- | --- |
| 1.0 · Press Play | Hear a continuous set offline and choose a music-driven scene. | [#31](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| 1.1 · Keep that moment | Save and replay a passage and follow the pulse in the tray. | [#35](https://git.kof22.com/KofTwentyTwo/Unda22/issues/35) |
| 1.2 · Fit the work | Match the session to the task, duration and desired intensity. | [#40](https://git.kof22.com/KofTwentyTwo/Unda22/issues/40) |
| 1.3 · Cinema | Direct the scene and use another display for the controls. | [#45](https://git.kof22.com/KofTwentyTwo/Unda22/issues/45) |
| 1.4 · My sound | Shape a sound and return to it in a fresh performance. | [#51](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51) |
| 1.5 · Hi-Fi Instruments | See stereo width, recent frequencies and a receiver display. | [#107](https://git.kof22.com/KofTwentyTwo/Unda22/issues/107) |
| 2.0 · Ask in plain English | Review suggested settings and DJ notes from the bundled model. | [#55](https://git.kof22.com/KofTwentyTwo/Unda22/issues/55) |
| 2.1 · Learn my taste | Compare alternatives and control private preference learning. | [#60](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60) |

## Working from the board

- **Ready** holds work whose prerequisites are met. The listening reference [#1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1) and native harness [#2](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2) start the first release. Run native checks locally. Reserve [#11](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) for a requested alpha trial. The first listening decision is [#10](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10).
- **1.0 · Planned** holds upcoming work for the first release. Follow the [Gitea issue workflow](../CONTRIBUTING.md#keep-the-gitea-issue-current) to record progress, commits and evidence. Move active work to **In progress**, then **Verification** for review. Use **Done** once the work has been accepted and merged.
- **1.x · Follow-ups** and **2.x · Local intelligence** preserve later options. A milestone groups a releasable outcome. A dependency records a concrete prerequisite. Decide whether to start each milestone after using the previous build. Preference learning can proceed without the language model.
- **Unscheduled** contains decisions with no release commitment. Each ticket states when to revisit the idea and what evidence would justify a release.

## 1.0 · Press Play

### Composition and listening

| Issue | Requires |
| --- | --- |
| [#1 · Define the Blue Hour sound from the original listening study](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1) | — |
| [#2 · Establish the Windows x64 native engine and headless test harness](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2) | — |
| [#3 · Schedule seeded musical events on one sample clock](https://git.kof22.com/KofTwentyTwo/Unda22/issues/3) | [#2](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2) |
| [#4 · Produce the Blue Hour kick, layered bass and percussion](https://git.kof22.com/KofTwentyTwo/Unda22/issues/4) | [#1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1), [#3](https://git.kof22.com/KofTwentyTwo/Unda22/issues/3) |
| [#5 · Give the pluck, pad and lead distinct voices](https://git.kof22.com/KofTwentyTwo/Unda22/issues/5) | [#1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1), [#3](https://git.kof22.com/KofTwentyTwo/Unda22/issues/3) |
| [#6 · Compose original harmony and develop recognizable motifs](https://git.kof22.com/KofTwentyTwo/Unda22/issues/6) | [#1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1), [#3](https://git.kof22.com/KofTwentyTwo/Unda22/issues/3) |
| [#7 · Arrange evolving long arcs and remember earlier themes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/7) | [#6](https://git.kof22.com/KofTwentyTwo/Unda22/issues/6) |
| [#8 · Mix and master the performance for long listening](https://git.kof22.com/KofTwentyTwo/Unda22/issues/8) | [#4](https://git.kof22.com/KofTwentyTwo/Unda22/issues/4), [#5](https://git.kof22.com/KofTwentyTwo/Unda22/issues/5) |
| [#9 · Render a repeatable 30-minute Blue Hour FLAC from the CLI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/9) | [#7](https://git.kof22.com/KofTwentyTwo/Unda22/issues/7), [#8](https://git.kof22.com/KofTwentyTwo/Unda22/issues/8) |
| [#10 · Review the first 30 minutes of Blue Hour while coding](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) | [#9](https://git.kof22.com/KofTwentyTwo/Unda22/issues/9) |
| [#28 · Compare three hour-long performances during real coding](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28) | [#8](https://git.kof22.com/KofTwentyTwo/Unda22/issues/8), [#18](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18), [#94](https://git.kof22.com/KofTwentyTwo/Unda22/issues/94) |

### Audio and device recovery

| Issue | Requires |
| --- | --- |
| [#13 · Stream the same performance through shared WASAPI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/13) | [#10](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) |
| [#14 · Recover safely from device loss, suspend and resume](https://git.kof22.com/KofTwentyTwo/Unda22/issues/14) | [#13](https://git.kof22.com/KofTwentyTwo/Unda22/issues/13) |
| [#96 · Generate Blue Hour natively at 96 kHz with a 48 kHz option](https://git.kof22.com/KofTwentyTwo/Unda22/issues/96) | [#12](https://git.kof22.com/KofTwentyTwo/Unda22/issues/12), [#14](https://git.kof22.com/KofTwentyTwo/Unda22/issues/14), [#92](https://git.kof22.com/KofTwentyTwo/Unda22/issues/92) |

### Player and tray

| Issue | Requires |
| --- | --- |
| [#15 · Create the thin WinUI player shell and engine boundary](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15) | [#13](https://git.kof22.com/KofTwentyTwo/Unda22/issues/13) |
| [#16 · Make Play, Pause and volume immediate and accessible](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16) | [#15](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15) |
| [#17 · Hold a groove with Stay here and leave it with Move on](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17) | [#7](https://git.kof22.com/KofTwentyTwo/Unda22/issues/7), [#15](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15) |
| [#18 · Keep playback alive in the tray and support media keys](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18) | [#16](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16), [#17](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17) |
| [#92 · Keep the player steady while changing volume and improve wide and compact layouts](https://git.kof22.com/KofTwentyTwo/Unda22/issues/92) | [#15](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15), [#16](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16) |
| [#94 · Show offline DJ notes for the current music and next phrase](https://git.kof22.com/KofTwentyTwo/Unda22/issues/94) | [#17](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17), [#92](https://git.kof22.com/KofTwentyTwo/Unda22/issues/92) |

### Visuals and layout

| Issue | Requires |
| --- | --- |
| [#19 · Isolate Direct3D rendering from the audio clock](https://git.kof22.com/KofTwentyTwo/Unda22/issues/19) | [#15](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15) |
| [#20 · Bring the Blue Hour eclipse to life entirely in shaders](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20) | [#19](https://git.kof22.com/KofTwentyTwo/Unda22/issues/19) |
| [#21 · Show visuals in the player or full screen on a chosen display](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21) | [#16](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16), [#20](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20) |
| [#93 · Show the live shader in the player and make the music response unmistakable](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93) | [#19](https://git.kof22.com/KofTwentyTwo/Unda22/issues/19), [#20](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20), [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21), [#92](https://git.kof22.com/KofTwentyTwo/Unda22/issues/92) |
| [#95 · Add a 1970s and 1980s Hi-Fi Spectrum shader driven by the actual stereo mix](https://git.kof22.com/KofTwentyTwo/Unda22/issues/95) | [#19](https://git.kof22.com/KofTwentyTwo/Unda22/issues/19), [#20](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20), [#93](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93) |
| [#97 · Show independent analog stereo VU meters with illuminated faces and moving needles](https://git.kof22.com/KofTwentyTwo/Unda22/issues/97) | [#93](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93), [#95](https://git.kof22.com/KofTwentyTwo/Unda22/issues/95), [#96](https://git.kof22.com/KofTwentyTwo/Unda22/issues/96) |
| [#98 · Fit every visual and the player at scaled window sizes and switch scenes live](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98) | [#92](https://git.kof22.com/KofTwentyTwo/Unda22/issues/92), [#93](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93), [#95](https://git.kof22.com/KofTwentyTwo/Unda22/issues/95), [#97](https://git.kof22.com/KofTwentyTwo/Unda22/issues/97) |

### Startup, support and diagnostics

| Issue | Requires |
| --- | --- |
| [#89 · Add AppKit About, support, issues and shared desktop controls](https://git.kof22.com/KofTwentyTwo/Unda22/issues/89) | [#15](https://git.kof22.com/KofTwentyTwo/Unda22/issues/15), [#16](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16) |
| [#99 · Show a branded Blue Hour startup with live component and audio device discovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/99) | [#89](https://git.kof22.com/KofTwentyTwo/Unda22/issues/89), [#98](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98) |
| [#100 · Trace player activity, musical changes and recovery in the AppKit log](https://git.kof22.com/KofTwentyTwo/Unda22/issues/100) | [#89](https://git.kof22.com/KofTwentyTwo/Unda22/issues/89), [#99](https://git.kof22.com/KofTwentyTwo/Unda22/issues/99) |
| [#101 · Show the live eclipse, creator and release details in About](https://git.kof22.com/KofTwentyTwo/Unda22/issues/101) | [#89](https://git.kof22.com/KofTwentyTwo/Unda22/issues/89), [#98](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98), [#99](https://git.kof22.com/KofTwentyTwo/Unda22/issues/99) |

### Build, reliability and verification

| Issue | Requires |
| --- | --- |
| [#11 · Rehearse a Windows x64 alpha build on explicit request](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) | [#2](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2) |
| [#12 · Guard musical timing and the audio master in CI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/12) | [#9](https://git.kof22.com/KofTwentyTwo/Unda22/issues/9), [#11](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) |
| [#22 · Enforce Windows, native and shader checks before merge](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22) | [#11](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11), [#12](https://git.kof22.com/KofTwentyTwo/Unda22/issues/12), [#16](https://git.kof22.com/KofTwentyTwo/Unda22/issues/16), [#17](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17), [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21) |
| [#29 · Prove eight-hour continuity and 24-hour stability under load](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29) | [#14](https://git.kof22.com/KofTwentyTwo/Unda22/issues/14), [#18](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18), [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21), [#98](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98) |
| [#30 · Test the signed candidate on a workstation and an ordinary laptop](https://git.kof22.com/KofTwentyTwo/Unda22/issues/30) | [#27](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27), [#29](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29), [#90](https://git.kof22.com/KofTwentyTwo/Unda22/issues/90), [#91](https://git.kof22.com/KofTwentyTwo/Unda22/issues/91), [#100](https://git.kof22.com/KofTwentyTwo/Unda22/issues/100), [#101](https://git.kof22.com/KofTwentyTwo/Unda22/issues/101) |

### Install, update and release

| Issue | Requires |
| --- | --- |
| [#23 · Package Windows x64 as MSI, Setup, portable ZIP and update assets](https://git.kof22.com/KofTwentyTwo/Unda22/issues/23) | [#14](https://git.kof22.com/KofTwentyTwo/Unda22/issues/14), [#18](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18), [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21) |
| [#24 · Sign the Windows binaries and verify the installer chain](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24) | [#23](https://git.kof22.com/KofTwentyTwo/Unda22/issues/23) |
| [#25 · Produce versioned release assets with checksums and provenance](https://git.kof22.com/KofTwentyTwo/Unda22/issues/25) | [#22](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22), [#24](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24) |
| [#26 · Automatically publish verified Gitea releases from protected version tags](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) | [#25](https://git.kof22.com/KofTwentyTwo/Unda22/issues/25) |
| [#27 · Deliver safe channel updates and rehearse recovery](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) | [#26](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26) |
| [#90 · Include a full per-user MSI in the verified Windows release](https://git.kof22.com/KofTwentyTwo/Unda22/issues/90) | [#23](https://git.kof22.com/KofTwentyTwo/Unda22/issues/23), [#24](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24), [#25](https://git.kof22.com/KofTwentyTwo/Unda22/issues/25), [#26](https://git.kof22.com/KofTwentyTwo/Unda22/issues/26), [#27](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) |
| [#91 · Use AppKit for automatic update checks and consented installation](https://git.kof22.com/KofTwentyTwo/Unda22/issues/91) | [#27](https://git.kof22.com/KofTwentyTwo/Unda22/issues/27) |
| [#108 · Open Unda22 to listeners and prepare public stable releases](https://git.kof22.com/KofTwentyTwo/Unda22/issues/108) | — |
| [#31 · Release 1.0 · Press Play](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) | [#28](https://git.kof22.com/KofTwentyTwo/Unda22/issues/28), [#30](https://git.kof22.com/KofTwentyTwo/Unda22/issues/30), [#108](https://git.kof22.com/KofTwentyTwo/Unda22/issues/108) |

## 1.1 · Keep that moment

| Issue | Requires |
| --- | --- |
| [#32 · Keep recent audio in a bounded local history](https://git.kof22.com/KofTwentyTwo/Unda22/issues/32) | [#31](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| [#33 · Save the last five minutes as a lossless moment](https://git.kof22.com/KofTwentyTwo/Unda22/issues/33) | [#32](https://git.kof22.com/KofTwentyTwo/Unda22/issues/32) |
| [#34 · Find, rename and replay saved moments in Library](https://git.kof22.com/KofTwentyTwo/Unda22/issues/34) | [#33](https://git.kof22.com/KofTwentyTwo/Unda22/issues/33) |
| [#110 · Animate the Windows tray eclipse with the music](https://git.kof22.com/KofTwentyTwo/Unda22/issues/110) | [#18](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18), [#93](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93), [#96](https://git.kof22.com/KofTwentyTwo/Unda22/issues/96) |
| [#35 · Release 1.1 · Keep that moment](https://git.kof22.com/KofTwentyTwo/Unda22/issues/35) | [#34](https://git.kof22.com/KofTwentyTwo/Unda22/issues/34), [#110](https://git.kof22.com/KofTwentyTwo/Unda22/issues/110) |

## 1.2 · Fit the work

| Issue | Requires |
| --- | --- |
| [#36 · Offer Deep Focus, Flow and Immersion with tempo lock](https://git.kof22.com/KofTwentyTwo/Unda22/issues/36) | [#31](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| [#37 · Soften the melody and manage changes during a hold](https://git.kof22.com/KofTwentyTwo/Unda22/issues/37) | [#17](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17), [#36](https://git.kof22.com/KofTwentyTwo/Unda22/issues/36) |
| [#38 · Resume the last session or begin a New Journey](https://git.kof22.com/KofTwentyTwo/Unda22/issues/38) | [#36](https://git.kof22.com/KofTwentyTwo/Unda22/issues/36) |
| [#39 · Shape a timed session with a gentle musical ending](https://git.kof22.com/KofTwentyTwo/Unda22/issues/39) | [#38](https://git.kof22.com/KofTwentyTwo/Unda22/issues/38) |
| [#40 · Release 1.2 · Fit the work](https://git.kof22.com/KofTwentyTwo/Unda22/issues/40) | [#37](https://git.kof22.com/KofTwentyTwo/Unda22/issues/37), [#39](https://git.kof22.com/KofTwentyTwo/Unda22/issues/39) |

## 1.3 · Cinema

| Issue | Requires |
| --- | --- |
| [#41 · Create Silk as a full procedural shader scene](https://git.kof22.com/KofTwentyTwo/Unda22/issues/41) | [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21) |
| [#42 · Create Vault 22 as a full procedural shader scene](https://git.kof22.com/KofTwentyTwo/Unda22/issues/42) | [#21](https://git.kof22.com/KofTwentyTwo/Unda22/issues/21) |
| [#103 · Orbit the eclipse over a musical phrase](https://git.kof22.com/KofTwentyTwo/Unda22/issues/103) | [#20](https://git.kof22.com/KofTwentyTwo/Unda22/issues/20), [#93](https://git.kof22.com/KofTwentyTwo/Unda22/issues/93), [#98](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98) |
| [#43 · Direct Cinema independently of the music](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43) | [#41](https://git.kof22.com/KofTwentyTwo/Unda22/issues/41), [#42](https://git.kof22.com/KofTwentyTwo/Unda22/issues/42), [#103](https://git.kof22.com/KofTwentyTwo/Unda22/issues/103) |
| [#44 · Control Cinema from a mini player on another monitor](https://git.kof22.com/KofTwentyTwo/Unda22/issues/44) | [#18](https://git.kof22.com/KofTwentyTwo/Unda22/issues/18), [#43](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43) |
| [#45 · Release 1.3 · Cinema](https://git.kof22.com/KofTwentyTwo/Unda22/issues/45) | [#44](https://git.kof22.com/KofTwentyTwo/Unda22/issues/44) |

## 1.4 · My sound

| Issue | Requires |
| --- | --- |
| [#46 · Complete eight related instrument families](https://git.kof22.com/KofTwentyTwo/Unda22/issues/46) | [#31](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) |
| [#47 · Make timbre and space evolve without destabilizing the mix](https://git.kof22.com/KofTwentyTwo/Unda22/issues/47) | [#46](https://git.kof22.com/KofTwentyTwo/Unda22/issues/46) |
| [#48 · Expose eight musical controls in Studio](https://git.kof22.com/KofTwentyTwo/Unda22/issues/48) | [#36](https://git.kof22.com/KofTwentyTwo/Unda22/issues/36), [#47](https://git.kof22.com/KofTwentyTwo/Unda22/issues/47) |
| [#49 · Ship eight curated presets and support personal variations](https://git.kof22.com/KofTwentyTwo/Unda22/issues/49) | [#48](https://git.kof22.com/KofTwentyTwo/Unda22/issues/48) |
| [#50 · Switch named local listening profiles safely](https://git.kof22.com/KofTwentyTwo/Unda22/issues/50) | [#43](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43), [#49](https://git.kof22.com/KofTwentyTwo/Unda22/issues/49) |
| [#51 · Release 1.4 · My sound](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51) | [#50](https://git.kof22.com/KofTwentyTwo/Unda22/issues/50) |

## 1.5 · Hi-Fi Instruments

| Issue | Requires |
| --- | --- |
| [#104 · Draw the stereo field on a green phosphor X–Y oscilloscope](https://git.kof22.com/KofTwentyTwo/Unda22/issues/104) | [#43](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43), [#97](https://git.kof22.com/KofTwentyTwo/Unda22/issues/97) |
| [#105 · Show a rolling 30-second 3D spectrum waterfall](https://git.kof22.com/KofTwentyTwo/Unda22/issues/105) | [#43](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43), [#95](https://git.kof22.com/KofTwentyTwo/Unda22/issues/95), [#96](https://git.kof22.com/KofTwentyTwo/Unda22/issues/96) |
| [#106 · Build a warm analog receiver with twin needles and a tempo dial](https://git.kof22.com/KofTwentyTwo/Unda22/issues/106) | [#43](https://git.kof22.com/KofTwentyTwo/Unda22/issues/43), [#94](https://git.kof22.com/KofTwentyTwo/Unda22/issues/94), [#97](https://git.kof22.com/KofTwentyTwo/Unda22/issues/97) |
| [#107 · Release 1.5 · Hi-Fi Instruments](https://git.kof22.com/KofTwentyTwo/Unda22/issues/107) | [#104](https://git.kof22.com/KofTwentyTwo/Unda22/issues/104), [#105](https://git.kof22.com/KofTwentyTwo/Unda22/issues/105), [#106](https://git.kof22.com/KofTwentyTwo/Unda22/issues/106) |

## 2.0 · Ask in plain English

| Issue | Requires |
| --- | --- |
| [#52 · Bundle the selected Qwen model and CPU runtime for offline use](https://git.kof22.com/KofTwentyTwo/Unda22/issues/52) | [#51](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51) |
| [#53 · Translate a request into validated Studio changes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/53) | [#39](https://git.kof22.com/KofTwentyTwo/Unda22/issues/39), [#52](https://git.kof22.com/KofTwentyTwo/Unda22/issues/52) |
| [#54 · Preview, edit, apply and undo a local suggestion](https://git.kof22.com/KofTwentyTwo/Unda22/issues/54) | [#53](https://git.kof22.com/KofTwentyTwo/Unda22/issues/53) |
| [#102 · Phrase optional DJ notes with the bundled in-process model](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102) | [#52](https://git.kof22.com/KofTwentyTwo/Unda22/issues/52), [#94](https://git.kof22.com/KofTwentyTwo/Unda22/issues/94) |
| [#55 · Release 2.0 · Ask in plain English](https://git.kof22.com/KofTwentyTwo/Unda22/issues/55) | [#54](https://git.kof22.com/KofTwentyTwo/Unda22/issues/54), [#102](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102) |

## 2.1 · Learn my taste

| Issue | Requires |
| --- | --- |
| [#56 · Collect only opt-in, local musical feedback](https://git.kof22.com/KofTwentyTwo/Unda22/issues/56) | [#51](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51) |
| [#57 · Compare passages privately in Listening Lab](https://git.kof22.com/KofTwentyTwo/Unda22/issues/57) | [#34](https://git.kof22.com/KofTwentyTwo/Unda22/issues/34), [#56](https://git.kof22.com/KofTwentyTwo/Unda22/issues/56) |
| [#58 · Rank approved musical candidates with a small local model](https://git.kof22.com/KofTwentyTwo/Unda22/issues/58) | [#57](https://git.kof22.com/KofTwentyTwo/Unda22/issues/57) |
| [#59 · Inspect, correct, freeze, export and erase learned preferences](https://git.kof22.com/KofTwentyTwo/Unda22/issues/59) | [#58](https://git.kof22.com/KofTwentyTwo/Unda22/issues/58) |
| [#60 · Release 2.1 · Learn my taste](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60) | [#59](https://git.kof22.com/KofTwentyTwo/Unda22/issues/59) |

## Unscheduled decisions

These issues document what would justify further work. No numbered milestone requires any of them.

### Capture, replay and content

- [#61 · Decide how bookmarks and longer history should work](https://git.kof22.com/KofTwentyTwo/Unda22/issues/61)
- [#62 · Specify portable .unda22 performance files and faithful replay](https://git.kof22.com/KofTwentyTwo/Unda22/issues/62)
- [#63 · Explore a new continuation from a saved passage](https://git.kof22.com/KofTwentyTwo/Unda22/issues/63)
- [#64 · Evaluate independently installed first-party collections](https://git.kof22.com/KofTwentyTwo/Unda22/issues/64)
- [#65 · Add export formats only for demonstrated editing or sharing needs](https://git.kof22.com/KofTwentyTwo/Unda22/issues/65)

### Audio and instruments

- [#66 · Evaluate exclusive output and DAC profiles beyond shared playback](https://git.kof22.com/KofTwentyTwo/Unda22/issues/66)
- [#67 · Evaluate personal monitoring and advanced mastering controls](https://git.kof22.com/KofTwentyTwo/Unda22/issues/67)
- [#68 · Evaluate new synthesis and effects against the existing palette](https://git.kof22.com/KofTwentyTwo/Unda22/issues/68)

### Workspace and preferences

- [#69 · Assess optional desktop shortcuts, startup and call handling](https://git.kof22.com/KofTwentyTwo/Unda22/issues/69)
- [#70 · Evaluate additional themes and display preferences](https://git.kof22.com/KofTwentyTwo/Unda22/issues/70)
- [#71 · Decide whether private listening insights are useful](https://git.kof22.com/KofTwentyTwo/Unda22/issues/71)

### Visuals and tools

- [#72 · Review additional shader collections one at a time](https://git.kof22.com/KofTwentyTwo/Unda22/issues/72)
- [#73 · Evaluate HDR, panoramas and advanced camera paths](https://git.kof22.com/KofTwentyTwo/Unda22/issues/73)
- [#74 · Evaluate a shader wallpaper mode](https://git.kof22.com/KofTwentyTwo/Unda22/issues/74)
- [#75 · Evaluate an internal shader editing and musical preview tool](https://git.kof22.com/KofTwentyTwo/Unda22/issues/75)
- [#76 · Assess offline audiovisual export](https://git.kof22.com/KofTwentyTwo/Unda22/issues/76)

### Research

- [#77 · Evaluate private reference-track analysis separately from training](https://git.kof22.com/KofTwentyTwo/Unda22/issues/77)
- [#78 · Test whether additional local models improve listening or visuals](https://git.kof22.com/KofTwentyTwo/Unda22/issues/78)

### Future platforms

- [#79 · Assess a native macOS edition after Windows](https://git.kof22.com/KofTwentyTwo/Unda22/issues/79)
- [#80 · Assess a Linux desktop edition after Windows](https://git.kof22.com/KofTwentyTwo/Unda22/issues/80)
- [#81 · Assess an iPhone and iPad listening edition](https://git.kof22.com/KofTwentyTwo/Unda22/issues/81)
- [#82 · Assess an Android listening edition](https://git.kof22.com/KofTwentyTwo/Unda22/issues/82)
