# 0002 · Give the Windows endpoint its own thread

Accepted for Windows x64. The listener can keep the same performance through pause and device replacement.

## Contract

The [player ABI](../../include/unda22/player.h) owns one engine and two workers. The caller serializes controls, reads snapshots and destroys the player exactly once. Creation starts paused at 20% linear gain. An explicit Play starts production. Only the producer touches the engine. It writes 1,024 frames per call until about two seconds are ready, then waits. The ring has 131,072 stereo frames. A late render is one block taking longer than its duration.

The endpoint thread opens the default multimedia render device in [shared mode](https://learn.microsoft.com/en-us/windows/win32/coreaudio/rendering-a-stream) and registers a [packet event](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-seteventhandle) before starting. WASAPI converts 48 kHz stereo float to the Windows mix format. The reported rate, channels and container width describe that mix. Physical converter precision, hardware latency and Bluetooth codec are unknown.

After 8,192 frames are ready, prime the endpoint with silence. On each event, copy and ramp only the free frames. Only a successful packet release advances the submitted frame count. The packet loop does no synthesis, allocation, logging or waiting for the producer. On a shortage, zero the remainder and restart from silence. Ramp gain over 240 frames. Muting advances music at zero output. Pause drains the short fade, then releases the endpoint.

## Route changes

The selected device ID stays private to the adapter. Player ABI 4 separates a deliberate Play from a media-key resume. A media request uses a single conditional transition from paused to playing on the same destination. A concurrent loss takes precedence. The endpoint worker retains the last approved ID across pause after it releases the client and unregisters callbacks. It checks that ID before activation and again after starting with silence. A missing approval or a different candidate on media resume returns device loss without sending music. Only an explicit Play can approve the current default. Recheck the default after subscribing. A different render default, missing endpoint, removal, timeout or [invalidated audio client](https://learn.microsoft.com/en-us/windows/win32/coreaudio/recovering-from-an-invalid-device-error) ends the attempt. A suspend notification also invalidates the attempt. Never automatically reopen on a newly connected device. The shell must explain the pause and offer intentional Play on the current output. Retain the unread frames, mix, seed, user gain and musical state. Frames already accepted by Windows might be lost at physical disconnect.

## Verification

Run the [headless and hardware suites](../../README.md#test-windows-playback). Simulated callbacks exercise default changes and device removal without changing system settings. A physical test measures time from a command to an observed packet or idle state, including polling at 10 ms intervals. These measurements exclude acoustic latency. Short process CPU and buffer measurements help diagnose regressions. They cannot establish workday stability.

For each real device record Windows build, mix rate, output type and power mode. Verify wired, USB and Bluetooth removal, a call, changing the output format, sleep and wake. For each interruption record whether audio stopped, whether the route changed silently, the submitted frame count before and after, and whether intentional Play retained the volume and groove. Include separate runs at 44.1 and 48 kHz while compiling. Keep untested combinations open in the project.
