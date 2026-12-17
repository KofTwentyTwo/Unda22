## Press Play

Blue Hour is one continuous progressive-house performance for Windows 11 x64. The melody unfolds over a steady pulse. Unda22 generates the music on your PC and starts quietly. Playback works offline without an account, a music library or an AI service.

### Startup and About

The Blue Hour eclipse appears on the splash and in the player on first launch. Music waits for **Play**. **Skip** or **Escape** opens the player immediately. Change **Settings → Show splash at startup** to remember your preference. An existing profile keeps its saved choice. Launching a second time brings back the same player.

The splash shows the built-in synthesizer, Windows audio and visual renderer. It lists available Windows outputs and inputs by name. Discovery reads device information only. It leaves the current output alone and never opens a microphone. Long lists advance automatically. If a device scan times out, the player still opens.

**Settings → About Unda22** brings back the eclipse and credits James Maes of KofTwentyTwo. Select **Project** to visit the repository or **Credits and licenses** for copyright, the license and dependencies. Both screens identify the version, Git build and UTC package publish date. A source build shows **Unpublished**. The eclipse follows the playing set and uses a quiet idle animation when paused. Turning off Windows animations keeps the image still.

**Settings → Activity log** opens a local timeline. Select **Follow** for live events or **Errors only** to isolate failures. The log lists each available Windows input and output, its role and its configured audio format when available. Discovery runs even if you skip or disable the splash. **Remove personal device names before sharing log excerpts.**

The log also identifies the Blue Hour seed, tempo, key, musical phrases, controls and playback interruptions. Each output stream shows the source and Windows mix formats. Buffer entries show queued source frames and their duration at stream changes, on underruns and every 30 seconds while active. This queue keeps music ready ahead of playback. It does not measure speaker latency.

### First session

1. Select your headphones or speakers in Windows and set a comfortable volume. Open Unda22 and press **Play**.
2. Leave **Flow** running to hear the full build. **Stay here** holds the groove at the next phrase. Use **Release** to let it develop again. **Move on** requests a change at a musical boundary.
3. Open **Visuals** and pick **Blue Hour**, **Hi-Fi Spectrum** or **Stereo VU**. The player is the default destination. Use **Show in** to choose full screen on a connected display. While visuals are off, choosing a display waits for your visual selection. While a scene is running, you can switch styles or move the current scene directly. The eclipse follows the bass, plucks and lead. The spectrum measures 24 bands of the stereo master before the volume control. Each VU needle follows the average rectified level of one channel before volume control. A 1 kHz sine at 0.2 peak amplitude (about −14 dBFS) reads 0 VU. Red indicates a strong passage and does not establish clipping. In full screen, move the pointer or press a key to reveal **Visuals** and **Exit full screen**. Controls hide after three seconds of inactivity. Press **Escape** to close the open chooser or exit full screen. Choose **Off** under **Visuals** for audio only. Unda22 remembers the selected style or Off. When a visual is enabled, the next session always shows it inside the player. Very short windows temporarily hide DJ notes to leave room for the artwork and playback controls. Enlarge the window to see them again. The optional scene uses Direct3D 11 and respects the Windows motion setting.
4. Close the player to keep listening in the notification area. Launch it again to reopen the controls. Use **Quit** to stop the performance and exit.

Unda22 remembers your window size and position when you quit. It reopens paused. If a display is disconnected, the window returns to an available work area.

With larger text, controls can move onto a second row. Scroll down to reach volume and **Quit**, or use **Ctrl+Q** in the player.

Hover over **Blue Hour**, the tempo, key or output line for an explanation. The **Listening guide** in **Settings** also covers these controls. **DJ notes** describes the current phrase and shows a queued direction or the number of bars until the next turn. You can hide it in **Settings**.

### Audio quality

The Windows preview generates stereo in 32-bit floating point at 96 kHz by default. For lower CPU use, choose **Settings → Audio quality on next launch → 48 kHz · Hi-Fi**. Use **Ctrl+Q** and reopen the app when ready to start a new session. Changing this preference leaves your current performance alone.

**Source** shows the native synthesis rate. **Windows mix** is the shared audio rate Windows reports for this output. When the rates differ, Windows resamples the music. A higher Windows mix rate by itself adds no detail. Neither number tells you the physical output precision or Bluetooth codec.

A media key can resume playback on the same output. After sleep or a change of output while paused, playback stays stopped even if you press a media key. Check the selected output in Windows, then press **Play** in Unda22 to use it.

### Installation and recovery

Choose either the full Windows Installer package (`.msi`) or Setup for a per-user installation. Both include the runtime and support offline listening. Install one format per channel. For portable use, extract the whole ZIP and open the launcher in its root. All three forms share settings on the same channel. Development and stable builds use separate profiles.

In a signed installation, choose **Check for updates** from Settings or the notification area. The player reads the public release list at git.kof22.com without signing you in.

To check once at launch, open **Settings → Automatic update checks** and choose **Turn on**. If a newer version is available, look for **Review update** in Settings. Select **Turn off** to stop startup checks. You can always listen offline.

Choose **Download** to verify a release while you listen. Choose **Later** to defer it, or **Restart and install** to end the session and apply it.

If **Updater couldn’t start** appears, your session stays open. Select **Done** and choose **Check for updates** again to retry. Unda22 repeats the checks and asks before downloading and restarting. You can also quit when convenient and use a verified offline installer.

Portable, unsigned and unverified copies use manual updates. Extract a new portable release to a fresh folder. If you prefer to update offline, use a verified installer for the same channel.

For a distributed build, verify its checksum and trusted publisher before installation. Keep a verified previous installer and a backup of your settings. If an update fails, quit the player and use the last compatible installer. Remove an installed copy through Windows Settings. To remove a portable copy, quit and delete its extracted folder.

If a display is unavailable, choose another connected screen. If the scene cannot open, the player returns to audio only and shows a message below the playback status. Try **Visuals** again. If files are missing, reinstall the verified package or extract the complete portable ZIP to a fresh folder.

For help, [open a public issue](https://git.kof22.com/KofTwentyTwo/Unda22/issues/new) with your version, Windows build, output format, display resolution and steps to reproduce. Remove personal information from logs before sharing.
