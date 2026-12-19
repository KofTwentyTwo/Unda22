# 0002 · Give the Windows endpoint its own thread

Accepted for Windows x64. The listener can keep the same performance through pause and device replacement.

## Contract

The [player ABI](../../include/unda22/player.h) owns one engine and two workers. The caller serializes controls, reads snapshots and destroys the player exactly once. Creation starts paused at 20% linear gain. An explicit Play starts production. Only the producer touches the engine. It writes 1,024 frames at 48 kHz or 2,048 frames at 96 kHz per call until about two seconds are ready, then waits. The ring has 262,144 stereo frames. A late render is one block taking longer than its duration.

The endpoint thread opens the default multimedia render device in [shared mode](https://learn.microsoft.com/en-us/windows/win32/coreaudio/rendering-a-stream) and registers a [packet event](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-seteventhandle) before starting. The client sends stereo float at the selected native synthesis rate and requests high-quality Windows rate conversion when necessary. The reported rate, channels and container width describe that mix. Physical converter precision, hardware latency and Bluetooth codec are unknown.

The original create and start functions remain at 48 kHz. The rate-selecting entry points accept either 48 or 96 kHz. Each session selects a single synthesis clock. Timing, envelopes, transients, reverb and delay lengths scale with it. The endpoint never sets the synthesis clock.

For the optional spectrum, the producer stores a separate bounded copy of the pre-gain master. Each atomic word carries the 32-bit float sample and its frame tag. A read ends at a submitted position and rejects future, overwritten and stale frames. The graphics client measures both channels with a Hann window of 4,096 or 8,192 frames. The audio workers never wait for analysis.

After eight packets are ready, prime the endpoint with silence. On each event, copy and ramp only the free frames. Only a successful packet release advances the submitted frame count. The packet loop does no synthesis, allocation, logging or waiting for the producer. On a shortage, zero the remainder and restart from silence. Ramp gain over 240 frames. Muting advances music at zero output. Pause drains the short fade, then releases the endpoint.

## Route changes

Player ABI 5 adds the submitted phrase origin and a flag for the eight-bar Move response. The UI uses the same frame clock as the device queue, including after a hold or pause. The producer stops before a block would extend the reserve past one bar, so a second command can still reach the next bar while the first waits for acknowledgement. Requests never rewrite rendered samples.

Player ABI 7 extends the 88-byte snapshot to 96 bytes. The last two words report the submitted listening mode and the next mode, with zero for no pending change. Clients and the Windows adapter must upgrade together. Creation rejects stale player or engine versions before starting workers. A mode uses its own pending request so a Flow selection cannot release Stay here. Both requests use the first unrendered downbeat at 120 BPM. If an opposite mode has already been rendered, it is reported first until the consumer crosses that boundary.

Player ABI 6 added two four-bar summaries to the snapshot. The [engine cue](../../include/unda22/engine.h) reads the cached phrase and the first four bars already waiting in the arrangement. Each word describes the bass route, first foreground notes, register, density, percussion and energy. The producer publishes both through the same tagged history mechanism as the visual event. The UI reads the final submitted frame, including at exact boundaries. It never calls the render owner. A held passage suppresses lookahead. A queued direction overrides both the preview and its accessible description. The engine export is additive and leaves the rendered audio unchanged.

The selected device ID stays private to the adapter. Player ABI 4 separates a deliberate Play from a media-key resume. A media request uses a single conditional transition from paused to playing on the same destination. A concurrent loss takes precedence. The endpoint worker retains the last approved ID across pause after it releases the client and unregisters callbacks. It checks that ID before activation and again after starting with silence. A missing approval or a different candidate on media resume returns device loss without sending music. Only an explicit Play can approve the current default. Recheck the default after subscribing. A different render default, missing endpoint, removal, timeout or [invalidated audio client](https://learn.microsoft.com/en-us/windows/win32/coreaudio/recovering-from-an-invalid-device-error) ends the attempt. A suspend notification also invalidates the attempt. Never automatically reopen on a newly connected device. The shell must explain the pause and offer intentional Play on the current output. Retain the unread frames, mix, seed, user gain and musical state. Frames already accepted by Windows might be lost at physical disconnect.

## Verification

Run the [headless and hardware suites](../../BUILDING.md#test-windows-playback). Simulated callbacks exercise default changes and device removal without changing system settings. A physical test measures time from a command to an observed packet or idle state, including polling at 10 ms intervals. These measurements exclude acoustic latency. Short process CPU and buffer measurements help diagnose regressions. They cannot establish workday stability.

For each real device record Windows build, mix rate, output type and power mode. Verify wired, USB and Bluetooth removal, a call, changing the output format, sleep and wake. For each interruption record whether audio stopped, whether the route changed silently, the submitted frame count before and after, and whether intentional Play retained the volume and groove. Include separate runs at 44.1 and 48 kHz while compiling. Keep untested combinations open in the project.
