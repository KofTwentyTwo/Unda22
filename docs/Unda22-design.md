# Unda22

Endless music for your flow state · KofTwentyTwo · Product design notes · 17 December 2026

**[Start with the release roadmap](Unda22-roadmap.md).** It defines what ships. These notes preserve the full design conversation across releases. **1.0** is one excellent endless Blue Hour performance, a Windows player and three optional shader visuals. Everything else can wait.

Start a session and return to the editor. A quiet four-on-the-floor pulse carries a few notes. Ten minutes later those notes have become a melody you recognize, and the bass is still exactly where you left it. Open the second screen and the same passage is unfolding in light. Close it and the performance continues.

**Design for staying in flow.** The listener should be able to settle into a rhythm and lose track of time without choosing the next track. Give the music room to move. Let the listener linger in a groove or steer the next turn without breaking the pulse. Over time, with permission, Unda22 should learn from those choices on the listener’s PC. That last step is [deferred](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60).

**Phase 1 is Windows only.** Blue Hour, the first sound of Unda22, draws on the long melodic builds and steady pulse of progressive house. The reference is the patience and melodic development of deadmau5’s *Strobe*. Every visual scene is optional and generated entirely by shaders.

**Delivery order.** Windows 1.1 shipped. Check the [shared player features](Unda22-roadmap.md#player-parity) in the Mac, iPhone and iPad previews. Use Core Audio and Metal on Mac. Verify locked-screen audio, interruptions and power on both mobile form factors. Studio and optional in-app AI follow on Windows and macOS in 2.0. Linux and Android remain unscheduled. See the [roadmap](Unda22-roadmap.md#delivery-order).

**Scope decision** — The eight design rounds establish a direction, not a single release checklist. The Windows CLI render is an internal listening test. The first public deliverable is an installable Windows application. Any AI feature must include its own local model and runtime as part of installation and work offline. The figures below are targets unless identified as measurements.

## The name

**Unda22** by **KofTwentyTwo**. The Latin [unda](https://logeion.uchicago.edu/morpho/unda) means wave. It connects the sound, the light and the water in the first visual study. The digits 22 carry the publisher’s signature. Use the spelling Unda22, one word with a capital U. **Blue Hour** is the first composition.

The original listening files retain the earlier working name Aphelion. The preliminary search found other uses of the Latin root, including [Unda Legio](https://noiseengineering.us/manuals/unda-legio/). Trademark, domain and store availability for Unda22 remain unconfirmed.

## What to hear

**Blue Hour** starts at 120 BPM in F♯ minor, matching the sketch the listener enjoyed. These are creative starting points. We have no evidence that any particular tempo or key reliably induces flow.

| Time in a proposed opening | What the listener hears | What carries through |
| --- | --- | --- |
| First 2 minutes | A muted kick, warm chords and a short, offbeat pluck with space after it | A pulse you can follow immediately |
| 2–5 min | An inner voice moves under the same notes. The pluck acquires a delayed answer. | The bass rhythm and the gaps between notes |
| 5–9 min | The answer becomes a melody. The chords widen as the filter opens. | Familiar harmony and steady perceived loudness |
| 9–12 min | The melody resolves once and recedes. A held note changes meaning over the incoming bass line. | The kick continues across the transition |
| Beyond | A different theme grows from the retained note. The original idea can return much later in a new voice. | No silence, countdown, track boundary or forced drop |

The key compositional insight comes from [Richard Cohn’s analysis of *Strobe*, sections 6.2–6.4](https://mtosmt.org/issues/mto.16.22.2/mto.16.22.2.cohn.html). A rhythm introduced in a short repeating figure becomes the organizing idea of a much longer passage. Give the listener a recognizable pattern, then gradually reveal its possibilities. Write original melodies, sounds and progressions.

## Musical direction

Let melancholy give way to euphoria. Aim for a spacious, hypnotic electronic sound with an underlying sense of hope. A melodic payoff should feel earned by what came before it. Keep those moments restrained in Deep Focus, allow occasional sweeping resolutions in Flow, and give them their full range in Immersion.

| Mode | Starting range | Character |
| --- | --- | --- |
| Deep Focus | 108–120 BPM | A dependable groove with room to think |
| Flow | 118–126 BPM | Slowly developing melodies over a steady pulse |
| Immersion | 122–130 BPM | Larger builds, releases and emotional peaks |

Favor 120–124 BPM overall. Allow manual selection and a tempo lock. Choose a stable tempo for each performance. Change the perceived energy through orchestration, rhythmic density and dynamics. A mode change should respect a locked tempo.

**Harmony and melody.** Use common tones, inversions, pedal tones and smooth voice leading to connect chords. Explore sevenths, ninths, elevenths, suspensions, borrowed chords, modes and gradual key changes. Introduce a short motif, leave space, then use transposition, inversion, rhythmic displacement and changes in instrumentation to develop it. Save the complete melody for a meaningful arrival. A later return can recall the same idea in a different harmonic setting.

**Rhythm.** The kick and bass should carry the groove even when the melodic parts are muted. Keep the kick consistent and the sub controlled. Use sidechain movement, restrained swing, small timing variations, changing hats and occasional interlocking rhythms. Avoid predictable buildups and intrusive fills.

**First complete palette.** Develop eight roles in depth before expanding. They are a tunable kick, layered bass, filtered pluck, wide pad, expressive lead, arpeggiated voice, percussion and atmosphere. Give each a family of related sounds. The five-instrument minimum for the first headless milestone is a checkpoint on the way to this palette. The full instrument families and effects collection can grow across releases.

**Effects.** Support smooth automation of algorithmic and convolution reverbs, tempo-synced stereo and ping-pong delays, chorus and ensemble, phaser, flanger, saturation, multimode filters, dynamic EQ, multiband compression, stereo imaging, sidechain processing, transient shaping and true-peak limiting. An instrument can gradually move from dark and distant to wide and present.

## What the research changes

| Evidence | Design consequence |
| --- | --- |
| [Kiss and Linnell, 2024](https://www.nature.com/articles/s41598-024-60218-z) found less reported mind-wandering and more task focus with preferred music in two vigilance experiments. The participants already listened to music during attention-demanding work. | Start from the sound this listener already likes. Treat that preference as more useful than a generic focus preset. |
| [Lesiuk, 2005](https://www.aaudxp-cms.aau.dk/media/ithhxegy/lesiukarticle2005.pdf#page=2) followed 56 software developers over five weeks. Mood and self-rated quality were lower during the week without music. | Measure enjoyment and perceived concentration separately from the quality of the work. The study cannot establish a gain in code correctness. |
| [Cheah and colleagues, 2022](https://journals.sagepub.com/doi/full/10.1177/20592043221134392) reviewed 154 experiments. Many effects were absent. Difficult tasks, language and memory showed more interference, especially with lyrics. | Keep vocals out. Make it easy to reduce prominent melody, take a quieter passage, or pause during demanding work. |
| [Matthews and colleagues, 2019](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0204539) found that moderate rhythmic complexity received higher pleasure ratings in their listening experiment. | Test one syncopated part over a dependable beat. The experiment measured enjoyment. The effect on coding remains open. |

**Testable idea** — During a difficult debugging session, the listener may want just as much forward motion and less new musical information. Test those two choices independently.

## The everyday player

**Rollout.** 1.0 covers playback, Stay here, Move on and optional visuals. Windows 1.1 adds Deep Focus, Less melody and more variety. Desktop 2.0 adds session controls. Capture and replay are deferred. The longer-term behavior below guides those additions.

Open directly to Player. One click starts the music, with no account, questionnaire or setup required. Keep the listening mode, performance name, key, tempo, quality, volume, transport, hold, capture and visual controls within reach.

- **Play** resumes the last session by default. Preserve it across restarts. **New Journey** starts a fresh performance. Playback on launch and a brief visual introduction are optional.
- **Deep Focus, Flow and Immersion** range from restrained accompaniment through long melodic builds to full musical peaks. All three receive the same audio quality. Energy changes the weight of the rhythm and bass without requiring a tempo or volume jump.
- **Less melody** lets the current lead finish, then thins the answering phrases while keeping kick, bass and harmony. This is the first control to test against simply turning the volume down.
- **Stay here** holds the current harmony, density and mood until released. Allow small variations. Show queued mode changes and let the listener cancel them. Release on a musically safe boundary. Keep Pause immediate.
- **Move on** asks for a fresh direction at the next suitable musical opportunity.
- **Bookmark, capture, replay and branch** let a listener mark a moment, save a passage, replay it or start a fresh continuation. Retain a bounded local rolling history of 5–30 minutes, defaulting to ten. Quick Save preserves the last five minutes by default. Keep the lossless sound, performance decisions, instrument and scene state, content versions and timing. Allow names, tags and notes. Expire unsaved history automatically.

Build first for personal use while keeping future distribution possible. Listening works offline without an account. The deferred learning proposal uses local feedback, saves, holds and skips. Let the listener inspect, adjust and reset preferences. There is no need to read source code, watch typing or infer a mental state.

## Windows experience

**Rollout.** Add a destination only when it has a finished use. Launch with Player and tray access. Studio joins the desktop player in 2.0. Library, recording and expanded Cinema controls are deferred. Preferences for later features stay out of earlier builds.

**Navigation.** Player handles listening, Library holds saved moments, performances, favorites and history, and Studio controls musical direction, instruments and effects. Settings is accessible separately. Cinema and Mini Player are alternate views of the same session. Moving between views leaves playback uninterrupted.

**Studio.** Offer energy, melody, warmth, depth, complexity, evolution, emotion and familiarity controls. Indicate pending changes until the music reaches a suitable phrase boundary. Keep the everyday player simple.

**Presets and profiles.** Presets describe how to compose. Start with Blue Hour, Midnight Protocol, Solar Drift, Deep Work, Afterglow, Momentum, Event Horizon and Zero Gravity. Let listeners create, duplicate, edit and save their own. A named local profile combines musical preferences with playback settings, visual choices and a preferred output device. Allow switching profiles during a session.

**Session length.** Endless playback is the default. A listener can choose 25, 45, 60, 90 or 120 minutes, or specify a custom duration. Plan an introduction, a sustained middle, musical peaks and a gentle conclusion around the chosen length. Offer a seamless continuation without alarms or forced interruptions.

**Tray mark.** Keep the 1.0 eclipse still. In the [deferred tray study](https://git.kof22.com/KofTwentyTwo/Unda22/issues/110), offer subtle motion while the player is in the background. Draw the rim and reflection from vector geometry at the taskbar’s actual pixel size. Let the reflection respond to the playing bass without moving the silhouette or flashing the tile. Respect reduced motion, pause and a saved static choice. Keep the full scene renderer asleep when its surface is hidden.

**Desktop integration.** Provide system tray, media key, Windows media playback, taskbar and configurable global shortcut controls. Offer launch at login, close to tray, automatic session recovery, optional call ducking and visual suspension. Preserve editor focus and avoid unsolicited notifications.

**Appearance and accessibility.** Offer Obsidian, Graphite, Midnight and custom themes, adjustable accents, interface density, typography, visible metadata and motion settings. Remember size and position and support always-on-top windows. Preserve keyboard access, readability and high-DPI support across configurations.

**Listening insights.** Offer optional, local, deletable statistics on listening duration, saved moments, musical preferences and changes over time. Keep the experience free of streaks, gamification and productivity scores.

## How to sustain a performance

**Agreed direction** — The local engine composes original progressions, melodies, bass lines, rhythms, patches and arrangements. Use a curated palette and musical constraints to maintain quality. Keep track of themes, harmonic relationships, timbres and unresolved tension so a melody can return in a different setting much later. A fixed performance of Blue Hour provides the listening reference.

Build the instrument collection incrementally across subtractive, wavetable, FM, granular, drum, physical-modeling and sample instruments. Begin with algorithmic composition and professional signal processing. Add local machine learning where it improves the result. Playback must work without a dedicated AI accelerator.

1. **Compose the material.** Keep the distinctive motifs and emotional resolutions deliberate. Use editable notes and synth patches where variation matters. Export aligned lossless instrument groups where a produced sound is hard to recreate live.
2. **Plan in phrases.** The arranger looks several phrases ahead, chooses a compatible destination, and keeps track of recent hooks. Change one prominent idea at a time. A new accompaniment can make a familiar motif feel different.
3. **Perform against one clock.** Schedule transitions on musical boundaries. Preserve delay and reverb tails. Assign the kick and low bass to one coherent part through each handoff. If new material is late, extend the current groove safely.
4. **Curate the exits.** Audition every allowed transition. A listener should be able to remember a theme without predicting exactly when the opening restarts. Continuous playback is feasible with a small library. Sustained variety over weeks requires additional writing.

**Choose among alternatives.** Before playback, rank candidate passages for harmonic coherence, melodic shape, rhythmic fit, novelty, emotional continuity, frequency conflicts, space in the arrangement and listener preferences. Start with deterministic rules and measurable audio characteristics. Introduce learned rankings only after listening tests demonstrate a benefit.

**Control repetition by part.** Preserve the kick, vary bass and percussion gently, and let repeated chords evolve through new voicings. Mutate arpeggios gradually. Track prominent hooks across sessions and allow deliberate returns after a meaningful absence. Guard against accidental reuse of entire arrangements.

**Listening Lab.** Offer a private, optional space to compare performances and save sounds. Associate explicit feedback with the musical settings that produced a passage. Capture both positive reactions and specific issues such as excessive repetition, density, brightness or distraction. Keep evaluation outside normal listening sessions.

This follows [interactive scoring techniques](https://www.audiokinetic.com/download/documents/WwiseProjectAdventure_en.pdf#page=152). Plan emotional direction 10–30 minutes ahead, harmony 1–5 minutes ahead, detailed performance 8–32 bars ahead and rendered audio a few seconds ahead. Keep distant plans revisable. Playback, timing, dynamics and continuity stay local.

## Hi-fi from source to output

The [Blue Hour sketch](aphelion-player-prototype.html) synthesizes stereo audio at 44.1 kHz in 32-bit floating-point buffers. The live player skips MP3 encoding. Browser, operating system and device may still convert the signal.

| Use | Target format | Reason |
| --- | --- | --- |
| Reference, Windows default | 96 kHz, 32-bit float stereo | Native synthesis with shared Windows output at the device mix rate. |
| Hi-Fi | 48 kHz, 32-bit float stereo | Lower CPU cost on the same output path. |
| Lossless save | Native-rate 24-bit FLAC, WAV for editing | [FLAC](https://xiph.org/flac/) reproduces the encoded samples exactly. File bitrate varies with the music. |
| Compact export | 320 kbps MP3 or 256 kbps AAC | Easy sharing when size matters. |
| Studio export | 32-bit floating-point WAV | Preserve the mix for further processing. |

At 48 kHz, 24-bit uncompressed stereo is 2,304 kbps. At 96 kHz it is 4,608 kbps. The best return comes from clean synthesis, controlled bass, [selective oversampling](https://www.fabfilter.com/help/pro-l/using/oversampling) for distortion-prone effects, consistent levels and glitch-free playback. Measure peak levels across the busiest transitions and loudness-match listening comparisons.

Use shared output by default so calls and system sounds can coexist. Offer [exclusive output on Windows](https://learn.microsoft.com/en-us/windows/win32/coreaudio/exclusive-mode-streams) as an advanced option. Support external DACs, device profiles and safe recovery without unexpected speaker playback. Show source format and actual device rate separately when known. A [Bluetooth connection](https://support.apple.com/en-us/118295) may introduce lossy compression even with a lossless source.

The mastering engine anticipates transitions and controls spectral balance, kick and bass separation, dynamics, saturation, stereo width and peaks. Test selective 2×–8× oversampling. Start around −16 to −14 LUFS integrated for extended listening with a −1 dBTP ceiling. Keep personal EQ, bass, width, dynamics, crossfeed and headphone correction separate from the saved master.

**Listening reference** — The [24-bit FLAC](aphelion-blue-hour-24bit.flac) and [320 kbps MP3](aphelion-blue-hour-prototype.mp3) contain the same 3-minute, 12-second arrangement and fade. The FLAC averages 1,479 kbps and occupies 35.5 MB. Its decoded 24-bit samples matched the master exactly. The higher bitrate alone does not establish an audible preference.

## Visuals on demand

**Off, Ambient, Flow, Cinematic and Immersive** are independent of the music mode, with optional automatic synchronization. On first launch the in-player Blue Hour eclipse is selected. Remember Off or a selected style across launches. A scene on a chosen monitor joins the current passage. Controls disappear when idle. Stop rendering hidden surfaces. Give the listener independent controls to hold the visual environment and lock the camera.

**All scene imagery is procedural GPU shader output.** Generate geometry, light, water, atmosphere, particles and motion in shaders. No source photos, prerecorded video, imported texture art or CPU-drawn backgrounds. Normal accessible player controls live outside the scene.

The first art direction is [Blue Hour — three shader keyframes](Unda22-shader-study.html). The eclipse moves gradually over a dark mountain lake. An incomplete ring of light follows the emerging melody. At the resolution, the reflection carries the light forward while the sky cools. The study is a set of selectable stills, separate from audio playback. The earlier browser player’s canvas artwork is superseded.

| Musical signal | Proposed shader response |
| --- | --- |
| Kick and bass | A small movement in the water and a slow shift in the depth of the glow |
| Pluck and lead | Fine highlights travel around the rim and decay with the notes |
| Harmonic movement | Color and atmospheric depth change over several bars |
| Long build and release | The sightline rises, the corona opens, then the reflection settles |

Favor long camera moves and local highlights. Avoid flashes, rapid cuts and camera shake. Offer reduced motion. Use 15–60 seconds for material changes, 1–5 minutes for camera moves, 5–15 minutes for environmental development and 15–45 minutes for scene changes as starting points. Themes can bring back recognizable visual elements.

The Windows player pairs Blue Hour with Hi-Fi Spectrum and Stereo VU. Cinema adds Silk, Vault 22 and a slowly orbiting eclipse. Hi-Fi Instruments adds an X–Y oscilloscope, a 30-second 3D spectrum waterfall and an analog receiver with twin needles and a tempo scale. The wider roadmap includes Singularity, Aether, Prism, Abyss, Infinity, Flux and Monolith. Build internal shader editing, hot reload, performance measurement and musical preview tools. Store scene versions, seeds, camera and environment state for replay and eventual offline video export.

Plan for independent controls and full-screen output, native ultrawide and portrait framing, optional panoramas and HDR on supported displays. Prioritize standalone visuals. Evaluate wallpaper integration separately, including occlusion, battery use and suspension.

The interface uses obsidian surfaces, warm amber and spectral accents, understated type and a wave-inspired 22 mark. The planned surfaces are Main Player, Mini Player, Tray, Cinema, Studio, Library and Settings. Include configurable global shortcuts.

## Windows architecture

Keep the application, engine, shaders, content, authoring tools, benchmarks, tests and documentation together in one planned repository, **KofTwentyTwo/Unda22**. The approved design separates responsibilities as follows.

| Component | Responsibility |
| --- | --- |
| Native music library | Modern C++ owns composition, instruments, synthesis, effects, mastering and performance state. Expose a small, versioned C interface. Keep operating system dependencies outside the musical core. |
| Windows audio | WASAPI handles device output. The audio callback delivers prepared buffers. Separate workers handle DSP, composition, recording and analysis. |
| Optional AI from 2.0 | Unda22 owns model loading and inference in the player process. Bounded CPU worker threads keep inference off the UI and audio threads. |
| Windows application | C# and .NET 10, WinUI 3 and CommunityToolkit.Mvvm with KofTwentyTwo.AppKit. Keep the shell thin and application logic independent of the UI. |
| Visual engine | Begin with Direct3D 11, Vortice.Windows and HLSL. Adapt Vigilia’s rendering, validation and capture patterns. Evaluate Direct3D 12 if profiling warrants it. |
| Library and CLI | SQLite holds local library data. The CLI supports headless generation, playback, lossless rendering, analysis, shader validation and benchmarks. |

The audio engine owns musical time. The renderer consumes read-only musical events on dedicated threads. Shader compilation, monitor changes, a busy UI or a late AI suggestion must never block playback.

**Performance files** use a documented, versioned `.unda22` container. Include the musical decisions, seeds, instrument and mix state, visual and camera state, interventions, version references and optional embedded lossless recordings. Keep FLAC and WAV export available separately.

**Content** ships in independently versioned, installable first-party collections for instruments, sound design, musical direction, visuals, composition and mastering.

**Baseline to validate** — Windows 11 x64, 8 GB RAM, a standard audio device and a Direct3D 11-capable GPU for visuals. No dedicated GPU, AI accelerator or internet connection is required for core listening.

Use the KofTwentyTwo Windows application template, architecture decision records, automated quality and coverage gates, native DSP regression tests, audio analysis, visual regression tests and performance benchmarks. Plan for signed installers, Velopack development and stable channels, and portable releases.

## First internal milestone

Produce a repeatable 30-minute instrumental performance from the Windows CLI before building the full desktop experience. Include at least five carefully designed instruments, original harmony and melody, evolving arrangements, musical memory, effects, mixing and lossless rendering. The existing short sketch is the listening reference. The milestone must stand on its own with the display off.

## How we will know

Listen to the proposed 12-minute opening within the first 30-minute performance. After that milestone, compare three distinct hour-long performances against a favorite mix at matched volume. Repeat under two conditions, routine implementation and difficult reading or debugging. Include quiet work as a baseline when possible.

After each session, record time to settle, distracting musical moments, changes made, perceived focus and willingness to listen again. Note work completed and rework separately. Avoid polls during the session. The strongest signal is choosing to play it again tomorrow.

Then add live visuals and repeat under compilation load. Check transitions, sleep, calls, device changes and monitor removal. Test eight hours without dropouts and 24 hours without sustained memory growth. Compare against professional material blind at matched levels. Windows is the only platform in the phase 1 acceptance tests.

On the reference workstation, target under 2% total CPU for background playback, under 512 MB of audio-engine memory for the initial collection and zero visual draws with visuals off. Target 60 FPS for standard visuals, native 4K and 5120 × 2160 support, and optional 120–165 FPS where sustainable. Reduce graphics and optional AI workload before compromising playback. Test ordinary Windows laptops as well as the workstation.

## Local intelligence

**All models run natively inside the application process.** Each AI-enabled Windows or macOS package places the model file and native runtime in the app installation. Unda22 calls the library directly. No helper executable, external model manager, background service, local API server or cloud endpoint participates in inference. The app owns installation, updates, cancellation and teardown.

**1.x** ships the algorithmic composer, musical memory, deterministic candidate evaluation and signal processing. No model is needed for endless generation, mixing, mastering or visuals. Given the same musical decisions, the synthesizer and its timing behave the same way with learning enabled or disabled.

**2.0** adds optional plain-language direction using the [selected bundled model and runtime](Unda22-roadmap.md#the-local-ai-decision). The user can type a request or continue using Studio. Optional DJ wording uses only verified musical facts and falls back to the authored Now and Next lines. Show the proposed settings, keep them editable and preserve the previous state for undo. No prompts or listening data leave the device. A late response cannot change a bar already in playback.

Load Qwen on the first request through the llama.cpp C API. Validate the installed weights before use. If loading or inference returns an error, discard the suggestion and keep playback and manual Studio controls available. Cancel outstanding work and release model resources on Quit. A fatal native crash can terminate the player because it shares the same process. Treat such a crash as a release blocker.

**Deferred preference learning.** Keep this independent of language requests. Start with a small regularized logistic regression trained from comparisons of two candidate passages using their musical features. Ship starter weights with the app and update only the local profile. Until feedback is useful, keep the original deterministic ranking. Learn enjoyment and suitability for concentration separately for each mode.

- Save and explicit comparisons carry more weight than an isolated skip. A hold applies to the current context. Closing the app says nothing about taste. Leave personalization off until enabled and explain what is kept, where and for how long.
- Balance preference and exploration. Initial exploration targets are 5% for Familiar, 20% for Balanced, 40% for Adventurous and 60% for Experimental. Apply musical quality checks to every choice. Validate these starting points through listening.
- Expose learned preferences and allow correction, freezing, rollback, export and deletion. Store the choices actually made so replay does not depend on re-running a model. Check reliable playback, variety, speed, memory and blind listening preference before adopting a model update.
- CPU operation is required. Evaluate GPU acceleration only if it improves the experience without interfering with playback, visuals or development workloads. Keep training away from real-time processing.

## Future options

These are ideas to revisit only if they solve an observed problem. No numbered release depends on them.

- **Capture and production.** Longer history, tags, branching from saved passages, embedded recordings, portable performance containers, independently installed content, multiformat export and offline audiovisual rendering.
- **Playback and workspace.** Advanced device and headphone profiles, reference-rate rendering, dedicated mastering controls, optional call handling, additional themes, global shortcuts and private listening statistics.
- **Visuals.** More collections, dynamic multi-display layouts, wallpaper, HDR, a full cinematic camera system and an internal shader authoring environment.
- **Musical research.** Test local reference-track analysis separately from training. Require explicit permission to retain imported analysis or use material for training. Record provenance, permitted uses and versions for original compositions, generated examples, licensed material and personal feedback. Verify rights to recordings separately from compositions.
- **Model experiments.** Consider learned melodic suggestions, arrangement critiques, sound design, mix evaluation, visual direction and neural synthesis only when they beat the current system in listening or visual tests. These are potential uses of shared capabilities. Each additional model must meet the same bundled, offline, reversible installation and quality requirements.
- **Ports.** Linux and Android remain unscheduled. Apple editions follow Windows 1.1.

The next work after planning is the 30-minute listening test. The [roadmap](Unda22-roadmap.md) is the source of release priorities.
