# Offline Blue Hour comparisons

These tools address #216–222 under roadmap PR #210. They never open a device, load a model, or change player settings. The private renderer uses the same score, oscillators and master as the engine. Build hooks edit disposable header copies under `out/flow` and reject missing or ambiguous substitutions. Rebuild after changing source. Neither renderer belongs in a package.

## Reproduce on a development machine

Use a VS x64 developer shell with Python 3.13 and FFmpeg (tested with 9.1). The optional research dependencies are NumPy 2.3.5 for arrays and FFTs and SciPy 1.16.3 for filtering and float WAVs. Both use BSD licenses. Install from reviewed wheels before disconnecting. Keep the environment inside ignored output. With a local wheelhouse use `--no-index --find-links PATH`.

```powershell
python -m venv out/flow
$py = 'out/flow/Scripts/python.exe'
& $py -m pip install --only-binary=:all: numpy==2.3.5 scipy==1.16.3
& $py tools/flow/build.py
& $py -m unittest discover -s tools/flow -v
& $py tools/flow/audio.py baseline out/opening --seed 22 --rate 96000 --order-seed 1
& $py tools/flow/audio.py pulse out/blind --seed 22 --rate 48000 --bars 1 --order-seed 33
& $py tools/flow/session.py out/blind --platform Windows --block 0
& $py tools/flow/session.py
```

On macOS use a C++20 compiler and `out/flow/bin/python`. This path needs a Mac check. Use fresh folders for each comparison. Keep the key with the coordinator. Give listeners only lettered WAVs and blank sheets. Choose a fresh recorded order seed per set. Silence, preferred music, tempo and duration can reveal conditions. The letters hide the treatment names only.

## Render choices

Use 48,000 or 96,000 frames/s. Use the integer without commas. The default 32 bars at 120 BPM last 64 seconds. For #216 repeat baseline for 22, 508 and 2026 at each rate. Use `--offset 32` to render through the entrance and retain the next 32 bars. Use `--bus pad`, `melody`, `drums`, `kick` or `bass` for dry taps. Drums exclude the kick. Leave the bus at mix for listening.

| Group | Variable and control |
| --- | --- |
| baseline | Untreated stereo master at source level. |
| tempo | 112, 120 and 128 BPM. Equal bars preserve event choices. Sixteenth opportunities per second are 7.47, 8 and 8.53. The bass gate, articulation and duck follow beat phase. Kick pitch, hat duration and echo times stay fixed in seconds. |
| accent | 120 BPM. The standard four offbeat hats per bar compete with two on alternate beats. Ticks, clap, bass and kick are unchanged. |
| voice | Use `--bars 44`. After a common 16-bar entrance, Move starts a four-bar answer. The scheduled exchange starts after 32 bars. Stay suppresses it and release starts after 40. Half-bar requests wait for the downbeat. A smooth blend exchanges the pluck center for a sine at the same phase and pitch, retaining stereo sides and reducing cutoff. The light option also softens pad cutoff. Compare light against trade to isolate pad color. |
| pulse | Untreated, 8 or 16 Hz sine gain on the stereo pad before mastering. Depth is ±5% with 250 ms smooth ramps. A frame bypass returns pad gain to unity immediately. Room and filter history may remain. |
| tuning | A4 at 440 or 432 Hz for pitched voices and bass. Drum synthesis, clock and sample rate stay fixed. |

Render state survives the exchange, including echo and room. The private direction schedule isolates voice changes from score steering. A paused render advances zero frames. Verify real pause, queued actions and tails in both players separately. Intervals are trial values. No new tempo, tuning or modulation control is proposed.

## Reading the report

`key.json` records the working revision, binary and PCM hashes, input settings, render wall time, frame counts, peak sample difference, LUFS and dBTP. Build and run at the same clean revision. Compare hashes within one toolchain. Wall time includes launch and file output. It cannot establish audio-thread CPU headroom.

Compute nonoverlapping 5 ms RMS across samples and channels, once unfiltered and once after two causal second-order Butterworth high passes at 2 kHz. The mono check averages channels first. The filter starts at rest on each excerpt, rolls off gradually and changes phase. Discard any partial final window. Subtract mean RMS and use a rectangular FFT at 200 samples/s. Report twice the bin magnitude divided by window count and mean RMS. Silence has zero depth. A transient train can exceed one. Phase is the complex angle relative to the first window index, undefined below 1e-9 depth. Window averaging attenuates fast movement. The nearest bins to 2, 4, 8, 16 and 32 Hz and one neighbor either side expose leakage. Resolution is 1/64 Hz for an opening. Avoid comparing phase across different offsets as if the starts coincided.

FFmpeg loudnorm input statistics measure integrated loudness and true peak. A single static gain targets −20 LUFS per comparison clip. Recheck each within 0.099 LU and at or below −1 dBTP. Reject failures without limiting. Retain raw levels for baselines. Matching changes absolute bus gains on exported clips. Compare isolated buses before matching. Maximum adjacent difference flags candidates for inspection without proving inaudibility.

## Optional listening and work

1. Start with quick.csv. At a comfortable level, ask about a recognizable change, intrusive fills, buzz, fatigue and distraction. Stop freely. Reject a distracting treatment. Reveal the key after recording responses.
2. For optional work.csv observations, choose comparable routine implementation tasks and different unfamiliar debugging tasks. Include silence, a familiar instrumental at a comparable level and the existing Blue Hour control. For voice, use control versus trade, then trade versus light. Keep task difficulty, setup and listening level comparable. Use successive block numbers to rotate order. Complete all rows of the order design only across willing sessions. Odd condition counts require twice as many blocks as conditions for pair balance.
3. At a natural break leave unknown fields empty. Allow never settled. Separate estimated onset, early and late distraction, fatigue, preference and voluntary return from error count, correctness, rework and completion. Include negative or inconclusive results, interruptions, learning and order effects. Collect no code, keystrokes, identity, biometrics or inferred mental state. Delete the local sheets to erase responses.
4. Record keep, revise or defer per clip and desktop in decisions.csv. Default to unchanged Flow when evidence is absent. Review alternatives in the console. Try `Less melody` or `? Deep Focus`, inspect before and after, then `apply`, `undo` or `cancel`. Pause and silence remain independent. Suggestions are simulated. Exit discards state.
5. Map requests for fewer leads to Less melody, a lighter texture to Deep Focus and a preserved or changed voice to Stay here or Move on. These are candidates for review. Defer unsupported effects, cross-session learning (#56, #60) and any change lacking desktop and listener evidence. Carry decisions to #55. Verify real offline manual and model paths independently.

See [measurements and evidence review](evidence.md) for current results.
