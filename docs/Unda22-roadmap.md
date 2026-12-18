# Unda22 release roadmap

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Issue index](Issue-index.md) · [Milestones](https://git.kof22.com/KofTwentyTwo/Unda22/milestones) · [Windows delivery plan](Windows-delivery.md)

**Endless music for your flow state.** Start a steady pulse, let a melody take shape and stay with the work in front of you. The music keeps going when you close the player window.

**Windows 1.0 is feature-frozen.** Guide this session with Stay here and Move on, or let Blue Hour unfold on its own. We want Unda22 to learn which musical choices keep you in flow over time. [Version 2.1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60) is where we plan to add that learning, with your permission and on your PC.

The remaining work is listening review, usability, testing, fixes and signed release verification. Follow the [release review and feature stories](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) for the evidence behind each decision. The [design notes](Unda22-design.md) preserve the longer-term ideas. After each release, use it for real work and decide whether the next improvement is worth building.

## 1.0 · Press Play

[First listening decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) · [Workday test](https://git.kof22.com/KofTwentyTwo/Unda22/issues/29) · [Release checklist](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31)

**One continuous performance with three optional visuals.** If development ends here, this should still be the player you open every morning.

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

Keep routine development builds local. The [protected release workflow](Windows-delivery.md) publishes signed previews, checksums and provenance. Stable 1.0 follows the [release review](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

## Proposed follow-ups

Each version keeps the earlier experience intact and adds one complete reason to upgrade. Each version opens its Gitea checklist with listener stories, individual work items and release criteria. The [issue index](Issue-index.md) lists their prerequisites. Ship fixes and musical improvements as patches whenever needed.

| Version | What becomes possible | Ready to release when |
| --- | --- | --- |
| [**1.1 · Keep that moment**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/35) | Save the last five minutes as lossless FLAC. Find, name and replay it in a small local Library. Optionally watch the [Windows tray eclipse](https://git.kof22.com/KofTwentyTwo/Unda22/issues/110) follow the music while coding. | One action captures what just played without interrupting the stream. It works after restart, handles a short session and keeps unsaved history bounded. The tray mark stays crisp across display scales and respects reduced motion. |
| [**1.2 · Fit the work**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/40) | Choose Deep Focus, Flow or Immersion. Use Less melody, resume a session, or start a new one. Choose endless playback or a timed musical arc. | A listener can soften a lead while debugging, queue or cancel a change during Stay here and finish a timed session gracefully, without a volume jump or alarm. |
| [**1.3 · Cinema**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/45) | Add Silk, Vault 22 and [Orbital Eclipse](https://git.kof22.com/KofTwentyTwo/Unda22/issues/103), where the moon crosses a glowing rim over a musical phrase. Set visual intensity independently, hold a scene, lock the camera and use a mini player on another monitor. | The new scenes feel distinct over a long session. Switching scenes, changing monitors or turning visuals off leaves playback uninterrupted. |
| [**1.4 · My sound**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/51) | Shape a performance in Studio, save the result as a preset and recall it from a local profile. Bring the full eight-part palette and curated presets into everyday use. | Reopening a preset reliably restores its character while producing fresh music. A new listener can still ignore Studio and press Play. |
| [**1.5 · Hi-Fi Instruments**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/107) | Watch stereo width on a green phosphor [X–Y oscilloscope](https://git.kof22.com/KofTwentyTwo/Unda22/issues/104), see the last 30 seconds on a [3D spectrum waterfall](https://git.kof22.com/KofTwentyTwo/Unda22/issues/105), or follow twin needles and the BPM dial on an [analog receiver](https://git.kof22.com/KofTwentyTwo/Unda22/issues/106). | All three shader displays measure the playing set accurately, fit every layout, switch live and leave the audio unchanged. |
| [**2.0 · Ask in plain English**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/55) | Describe a session in one sentence. The model runs inside Unda22 and proposes editable Studio settings or [phrases optional DJ notes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102). | On a clean, disconnected Windows machine, requests work without a separate model process or server. Ambiguous instructions leave settings unchanged and recoverable inference errors leave music playing. |
| [**2.1 · Learn my taste**](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60) | Opt in to private, mode-specific recommendations and compare passages in Listening Lab. Inspect, freeze, export or reset learned preferences. | Blind comparisons favor the learned choices over the existing composer without making sessions repetitive. Reset removes the learned state and restores the original behavior. |

**Stop after any row.** If the music feels repetitive, improve the compositions first. If Studio is easier than typing, skip the language feature. Preference learning can work independently.

## How the music develops

**1.0 · Make the movement audible.** [Review Blue Hour](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) with the screen off. Keep the pulse while the same musical idea passes from a pluck to keys, a glassy reply or a sustained lead. Compare the original and candidate at matched loudness. Listen through the first arrival and the handoff into the next arc. Keep the instrument study separate until it earns a second coding session. Check the DJ only after the listening decision.

**1.4 · Give each set an identity.** A focus setting changes how much attention the music asks for. A musical style changes how the music is written. Start [the eight preset studies](https://git.kof22.com/KofTwentyTwo/Unda22/issues/49) with these listening tests.

| Study | What to hear with the screen off | What the DJ can point out |
| --- | --- | --- |
| Blue Hour | A rising pluck over changing bass notes, a slow melodic build and a broad lead that pays it off. | The same figure returning in another register. |
| Midnight Protocol | Short bass replies in the spaces between kicks. A low, darker synth carries the hook while the drums gradually open up. | The bass taking the place of the lead. |
| Solar Drift | Longer, brighter chords and a high answering melody. Skip a beat in the accompaniment to make the return feel wider. | A chord ringing through the space before the answer. |
| Zero Gravity | Soft keys, long decays and a light pulse. Let an instrument fall away for several phrases before bringing it back. | The line that disappears and the note that brings it home. |

Render two fresh seeds per study. Match loudness, hide the names, and ask which takes belong together. Run a half-hour work session with each finalist. Record what changed, when it became distracting and which one the listener wants tomorrow. Reject a style if it takes a label or a color change to identify it.

**2.0 · Give the DJ a longer memory.** [Local phrasing](https://git.kof22.com/KofTwentyTwo/Unda22/issues/102) can connect a returning idea to an earlier moment or explain what a direction changed. Supply verified score events, discard stale responses and keep the short offline cues available.

## The local AI decision

The music engine works independently of AI in every release. Its own composition rules, instruments and effects generate the sound. The language model can describe a verified musical change or suggest Studio settings. The player falls back to authored DJ notes for missing, slow or inaccurate replies. For example, “Give me 90 minutes with warmer chords and fewer lead notes” becomes a suggested duration, warmth and melody level. A listener can review or undo the change.

**Selected model for 2.0** — [Qwen2.5-1.5B-Instruct, GGUF Q4_K_M](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/blob/main/qwen2.5-1.5b-instruct-q4_k_m.gguf), **1.12 GB** for the weights. One AI-enabled Windows installer includes Unda22, the GGUF file and a pinned Windows x64 CPU build of the native llama.cpp library. Keep the small player installer available for listeners who skip AI.

**Inference runs inside `Unda22.exe`.** The app loads the installed model through the [llama.cpp native API](https://github.com/ggml-org/llama.cpp/blob/master/examples/simple/simple.cpp) on its own worker threads. It never launches or connects to an external model host, including LM Studio, Ollama, a command-line runner, a Windows service or a localhost server. First use works offline without a download, API key, Python or dedicated GPU. Quit ends all inference.

- Load the model only on request, outside audio processing. [Constrain its output](https://github.com/ggml-org/llama.cpp/blob/master/grammars/README.md#json-schemas--gbnf) to supported settings. Validate ranges, respect locks and reject unsupported instructions. The engine owns timing, synthesis and mastering.
- Pin and verify the model file and runtime in the release build. Include the [model’s Apache 2.0 license](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/blob/main/LICENSE), [runtime’s MIT license](https://github.com/ggml-org/llama.cpp/blob/master/LICENSE) and applicable notices. The published size covers weights only. Memory, response time and accuracy still need testing on an 8 GB CPU-only Windows machine.
- In 2.1, train and run the small preference model inside the same app process, independently of the language model. The player must work with both disabled.

## Beyond the numbered releases

The [design notes](Unda22-design.md#future-options) explain these choices. Each link below opens a group of decision tickets with criteria and evidence to collect. No numbered release depends on them.

- [Capture, replay and content](Issue-index.md#capture-replay-and-content) cover bookmarks, longer history, portable performances, branching, installable collections and export. FLAC remains the permanent listening copy.
- [Audio and instruments](Issue-index.md#audio-and-instruments) cover exclusive output, DAC profiles, headphone correction, mastering and additional synthesis.
- [Workspace and preferences](Issue-index.md#workspace-and-preferences) cover shortcuts, launch options, call handling, themes and private listening insights.
- [Visuals and tools](Issue-index.md#visuals-and-tools) cover further shader collections, HDR, multi-display layouts, wallpaper, authoring and offline video export.
- [Research](Issue-index.md#research) covers permission-based reference analysis, local training and neural synthesis.
- [Future platforms](Issue-index.md#future-platforms) have separate decisions for macOS, Linux, iOS and Android. Windows is the only 1.0 target.
