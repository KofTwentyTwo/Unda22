# Optional desktop suggestions

Build this directory separately on Windows x64 with AVX2 or on an Apple
silicon Mac. The default player has no link or build dependency on this
library. The target is a staging input for the two desktop packagers.
It does not sign an installer or alter the default update channel.

```sh
cmake -S src/localai -B out/ai -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build out/ai --target ai_tests ai_smoke
ctest --test-dir out/ai -R ai_ --output-on-failure
cmake --build out/ai --target stage_ai
```

On the build station only, CMake verifies the pinned llama.cpp archive and
links the CPU implementation into the shared library. The explicit staging
target verifies the [Qwen GGUF and license](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/tree/91cad51170dc346986eccefdc2dd33a9da36ead9)
and copies the 1,117,320,736-byte model, library and license files into
`out/ai/LocalAI`. Set `UNDA_ASSETS` to an existing cache to reuse the
model and Qwen.LICENSE. Keep the entire directory together. SHA256SUMS
identifies this build before signing. Verify final signed bytes separately.
Pass the absolute LocalAI directory to ai_smoke to run the three labeled
requests and a cue choice through the shared library.

## Player contract

Load only the installed library by absolute path from the verified package.
Treat an absent component as ordinary manual Studio. Own one handle for
the session. Never call from the render callback. The worker verifies the
same open file it passes to llama.cpp, uses two CPU threads, samples one
token under a grammar and releases the model after each job. Quit cancels
and joins the worker. No server, runtime download, file tool or prompt log
is involved.

1. Snapshot the effective pending Studio settings and a revision. Advance
   that revision on session, preset, lock, pending or transport changes.
   The eight bytes in order are energy, melody, warmth, depth, complexity,
   evolution, emotion and familiarity. Each is 0 through 100. Minutes
   are 1 through 240, or zero for endless in the manual editor.
2. Call `unda_ai_ask`. Only STARTED accepts a new request. Poll from the
   control thread. On CLARIFY suggest “Try warmer chords and fewer leads
   for 90 minutes.” Keep manual controls active during the 20-second limit.
   The parser consumes the whole English request, taking ten-point steps
   for more or less of a named setting. It constructs one versioned JSON
   patch. Qwen can select that candidate or decline. Unknown phrasing,
   repeated fields and out-of-range steps require clarification.
3. On REVIEW use `unda_ai_preview` to show previous and proposed values.
   Edit with `unda_ai_edit`. Discard a preview to cancel it. Route Apply
   and Undo through the same synchronous Studio callback. On acceptance
   return a new revision. Studio owns the phrase boundary, Stay here,
   pending state and clock conversion. A stale undo is refused.
4. For visible, opted-in notes, show authored lines immediately. Use
   `unda_ai_cue` with submitted four-bar words and an earlier heard cue.
   A zero result preserves authored directions. Offer two verified
   phrasings to `unda_ai_note`. Only ALTERNATE may replace the visible
   line, within five seconds. Sampling is limited to once per 30 seconds.
   Cancel on hiding, pause, hold, release, a new cue or a new seed. Keep
   numbers and timing in the existing player and preserve its text layout.

The contract tests exercise a synthetic Studio callback. Desktop UI wiring,
signed package and upgrade tests, disconnected 8 GB Windows and Apple
silicon measurements, accessibility and human listening remain release gates.
