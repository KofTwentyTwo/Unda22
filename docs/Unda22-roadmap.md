# Unda22 release roadmap

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Issue index](Issue-index.md) · [Milestones](https://git.kof22.com/KofTwentyTwo/Unda22/milestones) · [Windows delivery plan](Windows-delivery.md)

**Endless music for your flow state.** Start a steady pulse, let a melody take shape and stay with the work in front of you. The music keeps going when you close the player window.

[Windows 1.0.0](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.0.0) shipped on December 18, 2026. [Windows 1.1.0](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.1.0) added [Deep Focus](https://git.kof22.com/KofTwentyTwo/Unda22/issues/36), Less melody and variations when phrases return. Flow remains the default. [Windows 1.1.1](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.1.1) fixed the blank player that could appear when checking for updates from the tray.

[Mac](Mac-player.md), [iPhone and iPad](../mobile/README.md) are in preview. Invited testers can install 1.2 (7) in TestFlight. Neither has a public App Store release. Desktop Studio and optional offline AI are planned for 2.0.

**[Windows 1.2.1](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.2.1) is the current stable release.** Choose the listening mode above Blue Hour or in the tray mini player. The next listening tests cover [Stay here and Move on](https://git.kof22.com/KofTwentyTwo/Unda22/issues/17) and [differences between modes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/37).

## Delivery order

The [1.2 player update](https://git.kof22.com/KofTwentyTwo/Unda22/issues/250) brings the same keyboard controls to Windows, Mac, iPhone and iPad. In the player, use Ctrl on Windows or Command on Apple keyboards with P for Play or Pause, U for Mute, Shift+H for Stay here or Release, and Right Arrow for Move on. Check output recovery and the activity log on each platform before release. Apple distribution is tracked separately.

On Windows, choose Flow, Deep Focus or Less melody from the mode label in the main player or tray mini player. While a change is pending, the arrow points from the audible mode to the requested one. Select the current mode to cancel a pending change.

| Milestone | What changes for listeners | Release check |
| --- | --- | --- |
| [Windows 1.1 · Focus and variety](https://git.kof22.com/KofTwentyTwo/Unda22/issues/40) | Choose Deep Focus, soften a lead with [Less melody](https://git.kof22.com/KofTwentyTwo/Unda22/issues/37) or leave Flow playing as [familiar phrases evolve](https://git.kof22.com/KofTwentyTwo/Unda22/issues/202). | Compare three seeded sessions while coding. Preserve the beat through holds, changes and release. Verify an offline upgrade from 1.0. |
| [macOS · Native player](https://git.kof22.com/KofTwentyTwo/Unda22/issues/205) | Start Blue Hour on Apple silicon, steer it from the menu bar and watch the eclipse in Metal. | [Compare seeded audio and the eclipse](https://git.kof22.com/KofTwentyTwo/Unda22/issues/79) with Windows, then verify sleep, device loss, hidden rendering, signed installation, notarization and updates. |
| [iPhone and iPad · Offline listening](https://git.kof22.com/KofTwentyTwo/Unda22/issues/208) | Keep listening with the screen locked. Use touch or remote controls and show the eclipse when visible. | [Test on a phone and tablet](https://git.kof22.com/KofTwentyTwo/Unda22/issues/81) through calls and route changes. Measure battery, memory and heat. Verify accessibility and signed distribution. |
| [Windows and macOS 2.0 · Studio and offline AI](https://git.kof22.com/KofTwentyTwo/Unda22/issues/55) | Shape a preset in [Studio](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51), resume a session or set a duration. Optionally describe a change, review it and undo it. | Compare requests with direct controls on both desktops. Verify disconnected first use, accurate [DJ notes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102) and uninterrupted audio during builds. |

### Player parity

Compare Windows, Mac, iPhone and iPad with the same seed and sequence of actions. Check Flow, Deep Focus, Less melody, Stay here and Move on at the same musical boundaries. Compare the elapsed time, DJ notes, volume, audio format, eclipse, spectrum and both VU meters. Verify offline playback and recovery when an output disappears. Record any gaps on the platform checklists above.

Share synthesis and timing in C++. Use native controls for the Windows tray, Mac menu bar and mobile lock screen. Ship one iPhone and iPad app with layouts designed for each device. Check one-handed use on iPhone and multitasking on iPad. Keep the first mobile release free of model assets.

## Deferred work

Recording and Library, the animated tray mark, Cinema, additional meters, Immersion, manual tempo lock, named profiles and private preference learning stay in the [backlog](Issue-index.md#deferred-work). Revisit them when listener feedback supports the work. None is required for desktop 2.0.

## 1.0 · Press Play

[First listening decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) · [Workday test](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29) · [Release checklist](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31)

**One continuous performance with three optional visuals.** This section preserves the original Windows scope and acceptance checks. Follow the linked issues for outstanding evidence.

- **Music.** Blue Hour, in Flow, around 120 BPM. Compose changing melodies and chords locally over a steady kick and bass. Give a short motif time to grow, resolve and return. Carry the pulse through transitions. Each new session takes a different route. Keep the [original listening study](aphelion-blue-hour-24bit.flac) as the quality reference.
- **Sound.** Generate 32-bit float stereo at 96 kHz by default. Offer a 48 kHz option for lower CPU use and show the Windows mix rate separately. Preserve dynamics, control peaks and handle headphone removal safely. Same fidelity with the window closed.
- **Player.** Play or pause, volume, Stay here, Move on and a live scene selector. Show elapsed listening time and [optional DJ notes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/94) that follow the instruments, bass and next four bars. Offer a deeper listening guide on hover. Stay here keeps the groove alive with small variations. Move on requests a new direction at the next musical transition. Support media keys and tray playback. A single click opens a compact controller with transport, volume and musical directions. Double-click brings the player forward. Quit stops the app.
- **Visuals.** Open the player with the Blue Hour eclipse on first launch. Remember the eclipse, 24-band Hi-Fi Spectrum, twin Stereo VU meters or Off. Drive the shaders from the music. Switch scenes in the player or on a selected full-screen display. Fit both meters and all bands on narrow and ultrawide screens. Stop drawing when hidden. The [visual study](Unda22-shader-study.html) is a reference for the look.
- **Startup and support.** Show the live eclipse during startup by default and in About. Include version, build and package publish date in both views. Link James Maes and KofTwentyTwo directly from the About credit. List Windows inputs and outputs with roles and formats in the local log, even when the splash is skipped. Record the music seed and phrases, stream transitions and queued audio. Provide the AppKit activity log, credits and support links through Settings.
- **Delivery.** Ship signed, self-contained Windows 11 x64 Setup, MSI and portable packages. Offer optional AppKit updates for verified installations. No account, setup wizard, model, service or network connection required to listen. Ship only working controls.

**Outside 1.0** — recording, Library, Studio, other listening modes and scenes, AI, accounts and platform ports. Remove unfinished controls entirely.

### Verification sequence

1. Render 30 original minutes from a repeatable seed with at least five polished instrument voices. Listen while coding. Record any distracting passages and repeat the listening check after musical fixes.
2. Sustain playback across a full workday. Test the Windows player during builds, device changes and sleep recovery.
3. Switch between the three shader visuals and verify uninterrupted playback. Test a clean installation and an upgrade.

### 1.0 release checks

- **Worth hearing again.** Compare three different hour-long sessions with a favorite mix at matched volume. No obvious arrangement loop or jarring transitions. You choose Unda22 again the next morning.
- **Comfortable to use.** Review every [layout and DPI boundary](https://git.kof22.com/KofTwentyTwo/Unda22/issues/98), keyboard controls, Narrator, reduced motion and the visibility of Settings and Visuals. Verify a stable volume drag with the player both wide and narrow.
- **Engineering quality.** Link the reviewed code, architecture decisions, native and managed coverage, analysis and regression results to [the Windows checks](https://git.kof22.com/KofTwentyTwo/Unda22/issues/22). Repeat affected checks after fixes.
- **Fits a workday.** Play eight hours without gaps while coding and compiling. Check memory over 24 hours. Enabling, hiding or losing the display never interrupts the beat.
- **Works out of the box.** Install and play offline on the workstation and an ordinary Windows laptop. Check headphone removal and sleep recovery. Measure the [performance targets](Unda22-design.md#how-we-will-know) for the features that ship.

Try the [signed Windows previews](../README.md#install-unda22-on-windows-11-x64) or [browse the source](https://git.kof22.com/KofTwentyTwo/Unda22). Numbered previews and Nightly builds have separate profiles and update feeds. Signed installations check their own channel at startup. You can [turn off automatic updates](Windows-player.md#installation-and-updates). Portable users update by downloading a fresh ZIP.

Keep routine development builds local. The [protected release workflow](Windows-delivery.md) publishes signed previews, checksums and provenance. Track remaining evidence in the [release review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

## How the music develops

**1.0 · Make the movement audible.** [Review Blue Hour](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) with the screen off. Keep the pulse while the same musical idea passes from a pluck to keys, a glassy reply or a sustained lead. Compare the original and candidate at matched loudness. Listen through the first arrival and the handoff into the next arc. Keep the instrument study separate until it earns a second coding session. Check the DJ only after the listening decision.

**Desktop 2.0 · Give each set an identity.** A focus setting changes how much attention the music asks for. A musical style changes how the music is written. Start [the eight preset studies](https://git.kof22.com/KofTwentyTwo/Unda22/issues/49) with these listening tests.

| Study | What to hear with the screen off | What the DJ can point out |
| --- | --- | --- |
| Blue Hour | A rising pluck over changing bass notes, a slow melodic build and a broad lead that pays it off. | The same figure returning in another register. |
| Midnight Protocol | Short bass replies in the spaces between kicks. A low, darker synth carries the hook while the drums gradually open up. | The bass taking the place of the lead. |
| Solar Drift | Longer, brighter chords and a high answering melody. Skip a beat in the accompaniment to make the return feel wider. | A chord ringing through the space before the answer. |
| Zero Gravity | Soft keys, long decays and a light pulse. Let an instrument fall away for several phrases before bringing it back. | The line that disappears and the note that brings it home. |

Render two fresh seeds per study. Match loudness, hide the names, and ask which takes belong together. Run a half-hour work session with each finalist. Record what changed, when it became distracting and which one the listener wants tomorrow. Reject a style if it takes a label or a color change to identify it.

**2.0 · Give the DJ a longer memory.** [Local phrasing](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102) can connect a returning idea to an earlier moment or explain what a direction changed. Supply verified score events, discard stale responses and keep the short offline cues available.

## Desktop 2.0 · Music for programming

Can a listener hear the music evolve when they listen for it and still follow a difficult piece of code? Keep the familiar 120 BPM performance available. Start with musical changes and test one variable at a time. The [research brief](Flow-research.md) separates developer studies, attention experiments and measurements of the music.

1. **Establish the baseline.** Publish the [listening guide](https://git.kof22.com/KofTwentyTwo/Unda22/issues/215) and [measure existing rhythm](https://git.kof22.com/KofTwentyTwo/Unda22/issues/216) across seeds, passages and sample rates. Keep pitch, pulse, modulation and sample rate distinct.
2. **Start, sustain and return.** Compare [tempo and offbeat accents](https://git.kof22.com/KofTwentyTwo/Unda22/issues/217) separately from [instrument handoffs](https://git.kof22.com/KofTwentyTwo/Unda22/issues/218). Try a familiar opening, let the same phrase return in another voice and give Move on a recognizable answer. Respect Stay here and Deep Focus.
3. **Test the claim.** Compare [8 and 16 Hz modulation](https://git.kof22.com/KofTwentyTwo/Unda22/issues/219) with an untreated passage. [Review binaural beats, 40 Hz and tuning](https://git.kof22.com/KofTwentyTwo/Unda22/issues/220) before considering further work. Keep these experiments out of the default mix.
4. **Decide what belongs in Studio.** Compare [reported absorption and actual task outcomes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/221) separately. Record [keep, revise or defer decisions](https://git.kof22.com/KofTwentyTwo/Unda22/issues/222) in the [desktop release review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/55). A decision to keep the current sound is valid.

Manual choices must work offline on Windows and macOS without the model. Keep feedback local and optional. Cross-session learning stays with [the separate privacy review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60). The player should never infer someone’s mental state from elapsed time.

## The local AI decision

The music engine works independently of AI in every release. Its own composition rules, instruments and effects generate the sound. The language model can describe a verified musical change or suggest Studio settings. The player falls back to authored DJ notes for missing, slow or inaccurate replies. For example, “Give me 90 minutes with warmer chords and fewer lead notes” becomes a suggested duration, warmth and melody level. A listener can review or undo the change.

**Selected model for 2.0** — [Qwen2.5-1.5B-Instruct, GGUF Q4_K_M](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/blob/main/qwen2.5-1.5b-instruct-q4_k_m.gguf), **1.12 GB** for the weights. Each AI-enabled desktop package includes Unda22, the GGUF file and a pinned native llama.cpp library for Windows x64 or Apple silicon. Offer a smaller player with manual Studio on both platforms.

**Inference runs inside the Windows or Mac player process.** The app loads the installed model through the [llama.cpp native API](https://github.com/ggml-org/llama.cpp/blob/master/examples/simple/simple.cpp) on its own worker threads. It never launches or connects to an external model host, including LM Studio, Ollama, a command-line runner, a Windows service or a localhost server. First use works offline without a download, API key, Python or dedicated GPU. Quit ends all inference.

- Load the model only on request, outside audio processing. [Constrain its output](https://github.com/ggml-org/llama.cpp/blob/master/grammars/README.md#json-schemas--gbnf) to supported settings. Validate ranges, respect locks and reject unsupported instructions. The engine owns timing, synthesis and mastering.
- Pin and verify the model file and runtime in the release build. Include the [model’s Apache 2.0 license](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/blob/main/LICENSE), [runtime’s MIT license](https://github.com/ggml-org/llama.cpp/blob/master/LICENSE) and applicable notices. The published size covers weights only. Memory, response time and accuracy still need testing on an 8 GB CPU-only Windows machine and on Apple silicon.
- If preference learning is scheduled, train and run the small preference model inside the same app process, independently of the language model. The player must work with both disabled.

## Beyond the numbered releases

The [design notes](Unda22-design.md#future-options) explain these choices. Each link below opens a group of decision tickets with criteria and evidence to collect. No numbered release depends on them.

- [Capture, replay and content](Issue-index.md#capture-replay-and-content) cover bookmarks, longer history, portable performances, branching, installable collections and export. FLAC remains the permanent listening copy.
- [Audio and instruments](Issue-index.md#audio-and-instruments) cover exclusive output, DAC profiles, headphone correction, mastering and additional synthesis.
- [Workspace and preferences](Issue-index.md#workspace-and-preferences) cover shortcuts, launch options, call handling, themes and private listening insights.
- [Visuals and tools](Issue-index.md#visuals-and-tools) cover further shader collections, HDR, multi-display layouts, wallpaper, authoring and offline video export.
- [Research](Issue-index.md#research) covers permission-based reference analysis, local training and neural synthesis.
- [Future platforms](Issue-index.md#future-platforms) keep Linux and Android open for review.
