# 0003 · Keep a single offline Windows performance

Adapt the [Windows app template](https://git.kof22.com/KofTwentyTwo/windows-app-template) for an unpackaged WinUI 3 player. Use .NET 10, CommunityToolkit.Mvvm and AppKit with centrally pinned packages, a mapped NuGet source and locked restore. The installer entry point calls Velopack before XAML. One named auto-reset event per channel and login session selects the owner. A duplicate signals the first window and exits before creating an engine.

## Boundaries

- The window manages system events, placement and activation. WinUI reads snapshots on a timer. Playback timing stays in the native engine.
- Core owns a view model, a SafeHandle and a sequential structure matching [the player ABI](../../include/unda22/player.h). Use the release DLL pair beside the application. Search the assembly and system directories. Reject an ABI mismatch before reading a snapshot. A missing or incompatible installation opens with recovery advice and a disabled transport.
- Keep UI actions on the dispatcher. SystemEvents captures a synchronization context for synchronous delivery. WinUI rejects that operation. Register callbacks with a plain context and restore the caller's context immediately. Only the system event thread needs to handle the suspend signal before Windows can sleep. It cancels active output and disarms media commands, then schedules the UI refresh. Display repairs also run on the dispatcher.
- Serialize suspend, transport commands and detachment of the native handle. No audio worker takes this lock. A queued media key must check current transport state. Forward media Play to the native same-device resume command so a late loss or an output change during pause cannot reopen on speakers. Only an explicit Play in the player can start or rearm a session after sleep. Quit joins the workers outside the lock. A saved preference never implies consent to play.
- AppKit stores player preferences and normal window bounds in settings. Validate input and clamp the prior rectangle to a connected work area. Keep a visible mute state, readable percentage, standard keyboard controls and a compact arrangement for small client areas.

## Graphics and lifecycle

Keep one music owner alive when the player moves to the tray. Associate Windows media controls with its HWND and activate them on deliberate playback. The optional D3D11 surface reads immutable playback values. A worker owns the device and presentation queue. An atomic event history tracks what has reached the Windows stream. A stalled or absent renderer cannot hold the audio thread. Dropping a display, closing the overlay and suspending the computer retire the visual surface.

While playback is active, the scene clock can advance from the last submitted position by at most the source frames already buffered, capped at one sixteenth note (125 ms at 120 BPM). A short dispatcher stall can otherwise freeze the renderer during builds. Only the presentation thread eases meter movements toward measured readings. Peak markers keep their measured values. Pause, device loss and reduced motion do not add any smoothing. A longer stall holds the last frame.

Compile two HLSL stages with the pinned Windows SDK before embedding the bytecode. Hardware and software capture tests use these resources. The visibility check uses only window geometry. It never reads desktop pixels. Opaque window rectangles approximate coverage, so unusual nonrectangular windows can hide more or less of the scene than expected.

## Template choices

Only x64 is in scope. Use the AppKit opt-out and duration for an in-window splash sharing its WinUI layout, build identity and shader with About. Query Windows audio endpoint metadata with a bounded wait. Do not open capture streams. A new signed installation checks its release channel at startup and prepares verified updates for explicit Quit. Honor saved opt-outs. Portable and unsigned copies skip installed update checks. The [update policy](../Windows-player.md#installation-and-updates) keeps network access separate from offline listening. The optional renderer can fail independently. Release its worker on dismissal and keep a readable background when graphics are unavailable.

## Verification

Use [the desktop suite](../../BUILDING.md#build-and-test-the-windows-player). Verify the UI-free Core against simulated and real DLLs. The UI suite starts a release process with a disposable AppKit profile, inspects the accessibility tree, resizes the window, checks duplicate launch, changes volume, mutes, closes and confirms the process exit and saved gain. The missing-library test copies the release tree to a private temporary directory and omits the player DLL there. Neither test should start audible playback.
