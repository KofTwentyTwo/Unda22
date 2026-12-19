# Unda22 • Music for programming flow

Research brief • 19 December 2026 • Windows engine 3, Blue Hour content 2

**Keep the beat. Change which instrument carries the listener through it.** For someone who already likes Blue Hour but loses track of its movement, try a recognizable musical handoff before adding any new pulse. Preserve the familiar bass and kick through a change of texture. Make that change audible enough to recognize on deliberate listening, quiet enough to ignore while tracing code.

No controlled developer study we found identifies a best BPM, brainwave frequency, musical tuning or time to flow. This is a targeted review, with primary studies and reviews selected for relevance. It is not a preregistered systematic review. Confidence below refers to applying each result to programming.

## What we know about programmers

- **Choice matters.** [Two surveys of 2,242 professional developers](https://ieeexplore.ieee.org/abstract/document/8669868) found that 63–88.2% listened at least sometimes, often while coding or doing repetitive tasks. The surveys describe habits. People who already work well with music may select it.
- **Mood and perceived work quality have the clearest direct support.** [Lesiuk 2005](https://doi.org/10.1177/0305735605050650) followed 56 developers for five weeks. Mood and rated work quality fell and time on task rose during music withdrawal. [Lesiuk 2010](https://pubmed.ncbi.nlm.nih.gov/21141770/) followed 24 developers for three weeks and found improvements in self-reported outcomes with preferred music. Fixed order, expectations and work changing from week to week limit attribution. Neither establishes when flow begins.
- **Feeling less taxed can itself be valuable.** In a [2026 NC State thesis, table 4.8](https://repository.lib.ncsu.edu/server/api/core/bitstreams/1a33f0a9-1595-4cc8-b6d6-8974be863ccf/content#page=55), 20 participants in remote programming pairs reported lower workload with selected instrumental music than in silence (NASA-TLX 39.68 vs 44.69, p = .009). Productivity did not significantly improve. Small student sample, shared pair outcomes and a thesis rather than independent replication limit generalization.
- **Task difficulty changes the tradeoff.** A [review of 95 articles and 154 experiments](https://doi.org/10.1177/20592043221134392) found many null effects and more interference with difficult tasks, language and memory, especially with lyrics. This gives moderate grounds to offer a sparse instrumental version and easy silence for unfamiliar code, documentation and difficult debugging. Keep DJ commentary visual and optional.

## Entering flow and staying there are separate questions

[Forty students performing a monotonous vigilance task](https://pubmed.ncbi.nlm.nih.gov/32748062/) reported more task focus and less mind-wandering with preferred music. Reaction time and variability did not significantly improve. That distinction matters when someone enjoys a long session yet makes more mistakes.

A [randomized study of 428 undergraduates](https://www.mdpi.com/2076-328X/15/4/416) measured self-reported flow during a backward digit-span task. High-arousal dance music fared worse than silence, and a Mozart condition fared better. The dance condition bundled tempo, rhythmic surprises and dynamic contrast. It cannot tell us that 120 BPM is harmful or that classical music will improve debugging. The flow questionnaire is more directly relevant than reaction speed, although the task is far from programming. Confidence for selecting a genre is low.

**Design implication.** Use familiarity to help someone settle in. Once underway, minimize events that demand a fresh interpretation of the groove. For repetitive work, enough musical change to sustain interest may help. For working-memory-heavy work, leaving space may matter more. Let the listener select these behaviors. Elapsed time cannot reveal whether someone is in flow.

## What Blue Hour already does

The [rhythm engine](https://git.kof22.com/KofTwentyTwo/Unda22/src/tag/v1.0.0/src/engine/rhythm.hpp) uses A4 = 440 Hz and a kick-linked gain curve. The [mix](https://git.kof22.com/KofTwentyTwo/Unda22/src/tag/v1.0.0/src/engine/master.hpp) gives the pad and echo different amounts of ducking. At 120 BPM each quarter lasts 500 ms. Eighths, sixteenths and thirty-seconds land every 250, 125 and 62.5 ms. These correspond to 4, 8 and 16 events per second. A repeating sharp kick can generate all those harmonics even without extra notes.

The baseline covers the first 64 seconds of three offline renders at 96 kHz, stereo 24-bit, with seeds 22, 508 and 2026. The local development CLI reported ABI 2, engine 3, content 2. This is the default unsteered opening, not a recording from a user or a comparison of release binaries. The three openings share the same basic percussion.

| Rate | Full mix, range across seeds | Upper band, range across seeds |
| --- | ---: | ---: |
| 2 Hz | 29.62–29.96% | 25.38–25.83% |
| 4 Hz | 19.41–19.49% | 84.24–84.38% |
| 8 Hz | 12.34–12.39% | 59.38–59.54% |
| 16 Hz | 7.04–7.06% | 25.94–26.06% |
| 32 Hz | 5.76–5.77% | 19.25–19.33% |

**How to read the numbers.** Each value is the amplitude of one sinusoidal component of the stereo RMS envelope relative to its mean. Values do not sum to 100%. They describe an audio signal. They cannot measure brain activity, perceived loudness, benefit or the modulation dose in any published study. Neighboring 15.75 and 16.25 Hz components stayed below 0.5% of the mean in both analyses. A periodic 16 Hz component is already present, particularly relative to the upper band's own mean. It may come from ordinary transients. The upper band can still be much quieter overall.

**Reproduce.** Use the [baseline protocol](https://git.kof22.com/KofTwentyTwo/Unda22/issues/216). The original analysis used Python, FFmpeg and the local Release CLI. It takes non-overlapping 5 ms windows of both channels, computes RMS after optional cascaded 2 kHz high-pass filters, then estimates 2 × |DFT coefficient| / sum of RMS samples. Each tested rate fits an integer number of cycles. These brief opening samples say little about an hour into the performance. Before comparing synthesis changes, repeat on different sections and inspect individual instrument buses. A rhythmic harmonic already in the mix can reinforce or cancel added modulation depending on phase.

## What deserves an experiment

### 1. Musical handoffs first • strongest fit to the listener feedback

- **Entry, first 16 bars (32 seconds).** Establish the kick and bass immediately. Introduce one recognizable three-note answer with gentle attacks. Avoid a loud reveal. This timing is a composition proposal.
- **Maintenance.** Every 32–64 bars (64–128 seconds), let an existing phrase pass from pluck to a softer, rounded synth. Hold pitches and timing constant for the first answer. Over four to eight bars, trade levels while keeping the bass, space and echo intact. Return to the original voice later so the change has a reference point. Vary the interval to avoid a predictable timer.
- **Deep Focus.** The 1.1 development branch already reduces lead activity and octave doubling. Compare that with Flow before adding DSP. When a melody is sparse, change the pad voicing or timbre without adding a competing part. Keep the option to turn music off.
- **Steering.** During Stay here, retain the foreground voice. For Move on, try a clearly different answer on the next musical boundary. Avoid a fill, cymbal crash or level jump as the only acknowledgment.

[Witek et al.](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0094446) found medium syncopation most appealing for pleasure and wanting to move in 66 listeners. Use that as a groove clue. Their outcome says little about concentration. Keep the downbeat predictable and try syncopation on one quieter upper part. [Thompson et al.](https://sites.utm.utoronto.ca/sites/sites.utm.utoronto.ca.glenn_website/files/download/ThompsonEtAl2012.pdf) found fast, loud music particularly disruptive to reading. If testing tempo later, compare 112, 120 and 128 BPM at equal perceived level with matched arrangement density. These are nearby musical alternatives, not validated optima. Tempo also changes the rate of any beat-synced effect.

### 2. Subtle 16 Hz modulation • promising, low confidence

[Woods et al., Experiment 4](https://pmc.ncbi.nlm.nih.gov/articles/PMC11499863/) tested modulation rate and depth in separate groups with short sustained-attention blocks. The rate comparison across 8, 16 and 32 Hz produced a rate × time × self-rated attention difficulty interaction (p = .048, partial η² = .048). The relative pattern over time favored 16 Hz for people reporting more difficulty. Depth did not yield a reliable advantage. An earlier comparison depended on presentation order. The [2026 correction](https://www.nature.com/articles/s42003-026-10015-3) disclosed Brain.fm employment and equity relationships. Independent direct replication in developers was not found. Neither the interaction nor a brain response establishes flow.

**Prototype only.** Keep exactly the same seed, arrangement and playback level. Compare untreated audio with a smooth 8 Hz and a 16 Hz gain oscillation on one sustained midrange synth. Start with gain = 1 + 0.05 sin(2πft), identical on both channels, approximately ±0.44 dB on that layer. Ramp it in and out. This is an engineering starting point, not a replication of the study. Leave drums, sub, master and visuals alone. Check the rendered envelope, loudness, true peaks, mono compatibility, roughness and fatigue. Reject variants that buzz, pump distractingly or make the listener turn the music down. Keep the experiment off by default.

### 3. Binaural beats, monaural beats and tuning • defer

- **Binaural** means separate tones delivered to each ear, usually through headphones. **Monaural** means the tones physically mix and produce beating. Regular gain modulation is another way to produce a physical envelope. None is interchangeable with playing a pure 16 Hz bass tone, selecting a 96 kHz sample rate, or measuring an EEG rhythm.
- A [22-study meta-analysis](https://pubmed.ncbi.nlm.nih.gov/30073406/) found a pooled effect of g = 0.45 across mixed outcomes including pain and anxiety. A [14-study EEG review](https://pmc.ncbi.nlm.nih.gov/articles/PMC10198548/) found five supportive, eight contrary and one mixed result. They asked different questions. Neither provides a coding prescription.
- [Three beta-beat experiments](https://pubmed.ncbi.nlm.nih.gov/33978805/) found no consistent attention benefit. In [80 participants across 16 conditions](https://pubmed.ncbi.nlm.nih.gov/39910150/), one gamma configuration benefited overall performance without slowing the decline in vigilance. A [small 40 Hz study](https://pubmed.ncbi.nlm.nih.gov/34245340/) reported opposing error effects for binaural and monaural stimulation. There is little basis for making headphone-only tones a default.
- [A 33-person tuning pilot](https://pubmed.ncbi.nlm.nih.gov/31031095/) measured attention to the music itself. Keep A4 = 440 Hz. We found no persuasive developer evidence for 432 Hz tuning, a 528 Hz tone, or an alpha, beta or gamma preset. Use pitch, EQ and sample rate for musical and engineering reasons.

## How to decide without interrupting work

1. First compare the current mix with the same seed and a single instrument handoff. Keep tempo, drum pattern, visual setting and integrated loudness matched within 0.2 LU. Use neutral labels and reverse the order across listeners. A quick audition can tell us whether the change is audible and pleasant.
2. In ordinary work sessions, alternate equivalent tasks in both orders. Separate familiar implementation from unfamiliar debugging. Include silence and preferred instrumental music as references when evaluating the whole product. Avoid replaying the same bug after learning its solution.
3. At a natural stopping point, ask when the person first felt absorbed, whether the music pulled them away, and whether they would choose it again. Allow “never settled in.” For formal evaluation, add a validated flow questionnaire. Retrospective onset is approximate. Compare early and late distraction separately. Check task correctness, rework and completion alongside enjoyment.
4. Prefer a setting when the same listener repeatedly chooses it without a meaningful correctness or fatigue penalty. Treat conflicting preferences as a reason to offer choice. A short audition can establish audibility only. Claims of sustained benefit require repeated work observations.
5. Only then compare modulation rates separately. Keep all observations optional and local. No source-code capture, keystroke logging or diagnosis inference.

[Return to the roadmap](Unda22-roadmap.md) · [Review the Studio decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/222)
