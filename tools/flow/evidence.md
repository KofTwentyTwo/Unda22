# Blue Hour evidence, 2026-12-20

Windows x64, MSVC C++20 /O2, engine 2, content 2, base cacc542, Blue Hour automatic Flow, no steering, stereo float32, 120 BPM, A4 440 Hz. Each opening starts at frame zero and lasts 64 seconds. The table gives normalized RMS envelope depth in the full mix plus the 8 Hz result after filtering. [Method and reproduction](README.md).

| kHz | Seed | LUFS | dBTP | 2 Hz | 4 Hz | 8 Hz | 16 Hz | 32 Hz | High 8 Hz |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 48 | 22 | -15.51 | -4.42 | .29837 | .19537 | .12461 | .07034 | .05732 | .62879 |
| 48 | 508 | -15.50 | -4.41 | .29508 | .19576 | .12435 | .07014 | .05733 | .62915 |
| 48 | 2026 | -15.52 | -4.41 | .29681 | .19623 | .12483 | .07044 | .05736 | .63018 |
| 96 | 22 | -15.52 | -4.52 | .29958 | .19409 | .12369 | .07059 | .05767 | .59382 |
| 96 | 508 | -15.51 | -4.49 | .29625 | .19449 | .12343 | .07038 | .05765 | .59399 |
| 96 | 2026 | -15.53 | -4.51 | .29803 | .19494 | .12389 | .07061 | .05764 | .59539 |

For seed 22 at 48 kHz, seconds 64–128 measured −15.35 LUFS and −4.27 dBTP with .12030 at 8 Hz. Opening percussion alone measured .72291 at 8 Hz and the dry pad .00130. Each bus has its own denominator. These values cannot be added to predict the sum. The untreated master already has strong periodic structure.

## Focused checks

- Two-second native controls matched the unmodified engine exactly at both rates. Silence measured zero. A 5% 8 Hz sinusoidal test must measure within 0.0002 depth and 0.002 radians of the window-adjusted phase. A four-per-second impulse train must measure depth two with adjacent leakage below 1e-10.
- At 48 kHz, seed 22, two bars, 112/120/128 BPM measured −20.01/−20.00/−19.99 LUFS. Sparse and standard hats both measured −20.00 LUFS. The one-bar tuning pair measured −20.01 LUFS each.
- At 48 kHz, seed 22, 44 bars, all six voice schedules measured −20.00 LUFS and −8.99 to −8.92 dBTP. Each prefix through its scheduled start matched the control exactly. Stay remained identical. The largest raw adjacent step was .170 or less. Recognition, fatigue and desktop continuity remain open.
- At 48 kHz, seed 22, two seconds, linked pad modulation raised the respective summed 8 Hz depth from .09416 to .09842 and 16 Hz from .06539 to .06976. At 96 kHz the pairs were .09307/.09738 and .06544/.06988. Levels matched within 0.02 LU across rates and peaks stayed at or below −8.71 dBTP. The pad test checks samplewise gain and bypass. Calibration checks AM sidebands on a pure carrier. Music sidebands may overlap existing partials.
- Windows TotalProcessorTime for one four-second offline render each, ordered control/8/16 Hz, was 94/94/109 ms at 48 kHz and 188/172/219 ms at 96 kHz. These coarse measurements include startup and file writing. No reliable incremental CPU estimate follows.
- Local scheduling and review tests cover position and predecessor counts, blank sheets for both platform labels, invalid suggestions, preview, undo, and blocked socket and file-open calls during simulated review. Only Windows ran here. There were no listening sessions, coding observations, installed-model tests or player changes.

## Evidence review and decisions

- **Investigate audible pad color only.** [Woods et al., 2024](https://www.nature.com/articles/s42003-024-07026-3) studied sustained attention with modulated music. Conditions, timing and listener differences matter. The [April 2026 correction](https://www.nature.com/articles/s42003-026-10015-3) discloses Woods’s employment and equity options at Brain.fm, which supplied music, and Hewett’s employment and equity during the work. A shallow pad treatment on a different score with optional coding observations cannot replicate that experiment.
- **Defer ear-specific beats and 40 Hz.** Separate 400 and 440 Hz channels contain one tone apiece. Combining them physically creates a 40 Hz beat. Modulating a 420 Hz carrier at 40 Hz instead produces a carrier plus 380 and 460 Hz sidebands. These are calibration fixtures. [A 2021 study](https://pubmed.ncbi.nlm.nih.gov/34245340/) reported an attention result without consistent EEG entrainment. [Two vigilance experiments, 2021](https://pubmed.ncbi.nlm.nih.gov/33978805/) gave mixed individual findings and pooled evidence against a 16 Hz benefit. [A 2023 systematic review](https://pubmed.ncbi.nlm.nih.gov/37205669/) found inconsistent EEG evidence. None establishes fewer coding errors. No headphone requirement.
- **Keep A4 at 440 Hz.** [The 2019 crossover pilot](https://pubmed.ncbi.nlm.nih.gov/31031095/) compared 432 and 440 Hz using physiological and subjective endpoints. Heart or respiratory rate cannot substitute for task correctness, rework or completion. [The 2018 528 Hz study](https://doi.org/10.4236/health.2018.109088) involved nine people and short endocrine and autonomic observations. It leaves coding performance, replication and the independent contribution of tuning unresolved. Defer both claims. Pitch reference and sample rate describe different properties.

Keep the current player sound pending voluntary evidence. Carry inconclusive or adverse findings to #55 alongside any positive ones.
