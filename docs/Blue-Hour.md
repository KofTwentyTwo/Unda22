# Blue Hour · listening notes and opening score

[Issue 1](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1) · [Original 24-bit master](aphelion-blue-hour-24bit.flac) · [Source sketch](aphelion-player-prototype.html) · [First listening decision](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10)

Keep the feeling of a tune coming into focus over a beat that was there all along. The first thing to protect is the space between plucks. The second is the way the bass returns after each kick. The lead earns its place by answering a rhythm the listener already knows.

## Windows 1.1 listening modes and returning phrases

Content revision 3 keeps the opening twelve minutes of Flow intact. From bar 361 onward, listen for the second call in each eight-bar phrase. The pluck either comes in a sixteenth early or waits a sixteenth. The lead answers on beat three or just ahead of the offbeat. The seed determines the timing. The hook keeps its pitches and the rhythm section keeps playing.

For a matched comparison, play 12:04 through 12:20 of the seed 22 Flow renders at 48 kHz, revision 2 first and revision 3 second. Both excerpts measured −15.4 LUFS and −4.4 dBTP without gain adjustment. The decoded samples matched through the first twelve minutes and differed in this excerpt. The [revision 3 fixture](../tests/references/blue-hour-v3.json) records that performance for regression checks. Record listener preference separately in [#202](https://git.kof22.com/KofTwentyTwo/Unda22/issues/202).

Deep Focus leaves the first and last notes of three-note calls. Less melody keeps the downbeat and lets earlier notes decay. During Stay here, the most recent selection waits for Release or Move on. Switching back to the current mode cancels a selection while its downbeat is still unwritten.

For the score comparison, count nonempty lead bars after the opening that match every pitch and rest four bars earlier through bar 1800. In 1.0.2, seeds 22, 271828 and 590477 produced 77 of 256, 63 of 246 and 52 of 258 matches respectively. Revision 3 produced zero such matches for these seeds. This measures one kind of repetition. Listening while coding remains a separate check.

## What is in the recording

Times are from the FLAC. At 120 BPM in 4/4 each bar lasts two seconds. The sketch plays 96 bars in twelve eight-bar phrases. Each chord usually has two bars. The tonal center is F♯ minor even though the first bass note is D.

| Time | Bars | Listening cue |
| --- | --- | --- |
| 0:00–0:04 | 1–2 | The kick, D bass, soft pad and first pluck start together inside a short fade-in. The kick lands every half second. Listen for the bass swelling back into the space it leaves. The first pluck accents at 0:00.375 and 0:00.750 pull against that grid. |
| 0:04–0:16 | 3–8 | Bass steps down to C♯ at 0:04, F♯ at 0:08 and E at 0:12. Above it, Dmaj9 → Aadd9/C♯ → F♯m9 → Eadd9. The pluck leaves the end of bar 8 open. Echo fills the gap without another strong attack. |
| 0:16–0:32 | 9–16 | The same contour returns. E6 changes the last color while the kick and bass articulation remain familiar. Listen for the quiet high answer behind the pluck. |
| 0:32–0:48 | 17–24 | B in the bass changes the starting point. A faint A4–C♯5–E5 lead and a second pluck figure enter. The phrase can pass as a change of texture before it reads as a tune. |
| 0:48–1:20 | 25–40 | A few pluck notes acquire an octave. The answering line is easier to follow. At 1:04, Bm11 opens a route through Dmaj9, Aadd9 and E6. The weight of the kick stays put. |
| 1:20–1:36 | 41–48 | The pluck climbs earlier in the bar. A higher pad voice and extra hat subdivisions brighten the spaces between kicks. The melody moves forward without a drum roll. |
| 1:36–2:08 | 49–64 | The lead gains a quiet upper octave. The original bass route returns at 1:36, then the F♯ bass arrival moves to the end of the next phrase. The familiar notes take on a different emphasis. |
| 2:08–2:24 | 65–72 | The most open statement starts on a different D voicing. Listen for the move through B to F♯ minor at 2:16, then the suspended feeling over E6. No break in the pulse marks the peak. |
| 2:24–2:56 | 73–88 | The brightness recedes. At 2:40 the octave reinforcement and busy hats drop away. The original interlocking pluck becomes easier to hear. This is the main release of tension. |
| 2:56–3:12 | 89–96 | The opening bass shape returns. The file fade starts at 3:01, F♯ lands at 3:04 and the final E6 leaves room for another phrase. Keep the harmonic opening in the live score and omit the file fade. |

### Reference checks

The source is the original Unda22 sketch under its working name Aphelion. Use the MP3 for convenience only. The FLAC contains 8,467,200 stereo frames at 44,100 Hz and 24 bits. FFmpeg's EBU R128 scan measured −14.5 LUFS integrated, 1.8 LU of loudness range and −4.1 dBTP. Those values describe this short study. The longer performance has its own [mix targets](Unda22-design.md#hi-fi-from-source-to-output).

To check the timestamps, decode the FLAC to stereo float samples. Call the sketch’s `makeScore(1)` once, then call the returned function with `(1, false)` 96 times. Compare its left and right buffers to corresponding channels from the file. The first absolute sample difference above 0.000001 of full scale appeared at 181.00009 seconds, where the exported fade begins. The original note schedule therefore gives useful timing even for quiet parts. Listening excerpts and this comparison establish the baseline. Long-session preference still needs a real coding session.

## First twelve minutes to compose

This is a new opening for the first 30-minute render. Use 120 BPM, 4/4, F♯ natural minor, with C4 as middle C. Count bars from 1 and sixteenth-note offsets within a bar from 0. Each offset is 125 ms. Phrase lengths below deliberately leave room for a four-bar pickup or turnaround.

**The seed.** Over Dmaj9, play a short muted A3 at offset 0, E4 at 3 and F♯4 at 6. Answer with C♯4 at 10 and E4 at 12. Leave the last three subdivisions empty. In the second bar, play C♯4 at 2, F♯4 at 5 and E4 at 8. Let the delay answer. Accentuate 0 and 6 gently. On the next chord, keep E4 and move the other notes by the shortest steps into its voicing. Avoid reattacking every sustained pad tone.

| Time | Bars | Direction for the arranger |
| --- | --- | --- |
| 0:00–2:00 | 1–60 | Bring in kick and ducked bass together. State the seed over Dmaj9 → Aadd9/C♯ → F♯m9 → Eadd9, two bars per chord. Keep the pad dark. In bars 9–32 alternate a missing answer with a delayed one. In 33–56 move an inner C♯4 down to B3 while E4 stays. Use bars 57–60 for Bm11 → E6. Let the last pluck decay. |
| 2:00–5:00 | 61–150 | Bring back the opening bass movement. Answer every other pluck phrase with A4, C♯5, E5 at offsets 0, 6, 12, then leave a bar clear. Gradually exchange the last two notes for B4, A4. At bar 109 move through Bm11 → Dmaj9 → Aadd9 → E6. Save the high octave. Thin the final two bars to bass, pulse and a held E4. |
| 5:00–9:00 | 151–270 | Let E4 continue into Dmaj9. Open the pad filter, then widen its upper voices. Only after the ear settles, introduce the quieter hat subdivision and displace the pluck answer. Over Dmaj9 → Bm11 → F♯m9 → E6, bring the lead’s first three notes into a longer line. Keep the low end centered. Leave the last answer unfinished. |
| 9:00–12:00 | 271–360 | At bar 271 state A4–C♯5–E5. In bar 272 answer E5–C♯5. In bars 273–274 move B4–A4 over Aadd9/C♯. Let G♯4 settle to F♯4 over F♯m9 in bar 275. Give that statement one clear foreground appearance. Remove the bright doubling, then the extra hats. By bar 357 sustain E4 over E6, then Dmaj9. At bar 361 keep E4 over Bm11 while a new bass direction takes over. |

The same rhythm should be recognizable in a different register well after minute twelve. Carry one idea across each transition and change the next phrase around it. Preserve effect tails and the underlying beat. Never route back to bar 1 simply because the map ended.

## Listening decision

**Keep steady** the half-second kick spacing, pocket after the kick, sub level, perceived loudness and a single clear foreground part. **Vary** the answer, inversion, register, filter opening, hat density and length of the wait before a return. Change one prominent element at a time.

Reject a passage and note the timestamp if any of these happen during ordinary programming or difficult reading.

- A missing or doubled downbeat, bass surge, abrupt cutoff or obvious restart makes the handoff audible.
- A piercing lead, wash of delay, dense competing hooks or repeated fill makes the listener turn down the volume to read.
- The entire opening repeats on schedule, or the first melodic arrival has no recognizable relationship to the seed.
- The build relies on a louder master, silence, a countdown or a compulsory drop.

Use original notes, patches and synthesis. Keep provenance and permission for any additional sound. Compare external listening references privately at matched loudness. Record whether the listener would choose another session after work, separately from technical checks.
