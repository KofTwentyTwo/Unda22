# Parser scope

Reviewed 16 December 2026 for the headless harness and private study. The CLI accepts `--smoke` or `--pcm SEED SECONDS`. Tests reject missing, unknown and extra arguments, signs, overflow, zero duration, excessive duration and fractional input. The C boundary receives a version, an opaque handle, a seed, a sample buffer and counts. Contract tests cover nulls, maximum frame counts, short buffers and ownership. The native runtime parses no user content. The developer export tool supplies generated PCM and the resulting FLAC to local FFmpeg tools.

The maintainer reviews this assessment at least every 90 days and whenever input boundaries change. Revisit before adding external content, file import, model input or user-provided configuration. Record parser-specific invariants, campaigns and replay instructions before such a parser ships.
