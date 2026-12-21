# ADR-0001 · Render through a versioned C interface

**Accepted** · 16 December 2026 · [Issue 2](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2)

## Context

We need to render a repeatable performance before building a Windows player. The CLI, later WASAPI host and eventual WinUI application need the same musical state and sample stream. A sound device cannot be a prerequisite for testing the engine.

## Options considered

- A C++ class shared with each host is convenient inside one build. Exposing its layout, exceptions or allocator across the boundary ties the player to the compiler and runtime.
- A separate rendering process would isolate faults. It adds scheduling, buffer transport and lifetime coordination before the first listening test.
- A native library with a small C interface lets the console program test the eventual interop boundary directly. All callers must obey explicit ownership and size rules.

## Decision

Use the third option. The [public C header](../../include/unda22/engine.h) defines the contract. A C17 executable consumes the same C++20 DLL that a future managed host can load. Only the host may own device, display or file I/O. The engine accepts memory and frame counts. It never calls the OS audio stack.

1. Query the ABI version and pass the version compiled into the client to `unda22_create`. A mismatch fails before allocation. Increment the version for incompatible signatures, layout, calling convention, status or sample format changes.
2. Pass the address of one empty handle slot. A successful create transfers responsibility for disposal to that owner. Serialize operations per handle. Different handles have independent state. The library allocates and frees its own memory. No C++ types or exceptions cross the interface.
3. Supply writable, interleaved left/right 32-bit floating-point PCM storage at 48 kHz. Capacity counts individual samples. A frame consumes two samples. The library borrows the buffer for the call only. A zero-frame call may use a null buffer. Invalid arguments or inadequate capacity leave the buffer and render position unchanged.
4. A new handle starts in diagnostic mode. Call `unda22_start` with an unsigned 64-bit seed to select Blue Hour at frame zero. This additive entry point requires the matching library. The old diagnostic entry points keep their behavior. Reset restores the current seed or the original probe. Destroy takes the address of the owning handle and clears it. Destroying the empty slot again succeeds. Copied stale pointers and undersized allocations with false capacity are caller errors that the ABI cannot detect.

## Consequences

The engine can render without a window, endpoint, GPU, network, model or account. The in-process caller shares the library's fault domain, so validate all sizes before writes and keep the hot path free of allocation, locks and logging. Native code is trusted within that process.

The diagnostic emits 220 Hz on the left and 330 Hz on the right at 1/16 peak amplitude. Both complete whole cycles every second, which gives a precise wrap test. Only the oscillator phase wraps. The [musical clock](../../src/engine/transport.hpp) tracks frames from the beginning of the session.

## Seeded transport

The engine visits sixteenth notes in half-open frame ranges. A tick at the end of a request belongs to the next block. At 48 kHz, tick `t` starts at `floor(t × 720000 / bpm)`. Divide the absolute tick into quotient and remainder first to avoid an overflowing product. The clock rounds down by less than one frame even after a day. Each session queues 128 ticks, replenishing one for each event delivered.

The seed, absolute tick and lane identify each integer choice. Melody, rhythm and timbre occupy separate lanes. Adding or skipping a choice in one leaves the others unchanged. The trace includes engine and content revisions. Increment them when timing or musical interpretation changes. The C ABI version tracks compatibility separately. Engine ABI 3 rejects older engines at creation because ABI 2 lacks the Less melody action. Engine revision 3 applies a listening mode to a copy of each written bar. Deep Focus leaves the pulse and chord progression intact, omits the middle pickup on three-note leads, reduces new lead strikes and late plucks, and drops octave doubles. Returning to Flow restores the written notes without cutting off ringing voices. Less melody keeps only the opening downbeat of each lead bar. The four-bar guide preserves the bars already played when a mode changes. Content revision 3 varies the timing of returning phrases after the first twelve minutes of unsteered Flow.

Run `ctest --preset windows-x64 -V -R engine.transport` to inspect the trace. At 120 BPM, seed 22 and revisions 3/2, bar 8 (zero based) starts at frame 768000 with choices 3151194514, 2866873196 and 1734931351. Restarting must reproduce all three. Seed 23 starts the same bar with 1176784644, 2798220770 and 883577784. The test also advances a simulated day at 123 BPM. This checks the clock alone. The full player still needs a real-time endurance test.

Compare event traces exactly. Require identical float samples for the same binary, seed and CPU across resets and block splits. Do not assume different math libraries give bit-identical audio. Remeasure changes in toolchain or architecture before accepting a new audio baseline.
