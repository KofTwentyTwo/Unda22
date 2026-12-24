## Unda22 for Windows

Blue Hour is one continuous progressive-house performance for Windows 11 x64. The melody unfolds over a steady pulse. Unda22 generates the music on your PC and starts quietly. Playback works offline without an account, a music library or an AI service.

For current availability, see the [project page](https://git.kof22.com/KofTwentyTwo/Unda22) and [official releases](https://git.kof22.com/KofTwentyTwo/Unda22/releases). A preview build may have different controls. Check **Settings → About Unda22** for your version and build.

### Press Play

In 1.2, select the mode above Blue Hour or in the tray mini player to switch between Flow, Deep Focus and Less melody. The main player also accepts **Ctrl+P** for play or pause, **Ctrl+U** for mute, **Ctrl+Shift+H** for Stay here or Release, and **Ctrl+Right** for Move on.

1. Select your headphones or speakers in Windows and set a comfortable volume. Open Unda22 and press **Play**.
2. Leave **Flow** running to hear the full build. **Stay here** answers with a descending echo and holds the groove with small variations. Use **Release** to let it develop again. **Move on** starts an eight-bar answer with a new bass root and syncopated melody. Commands land on the first bar beyond the playback buffer, usually two to four seconds after a click while playing.
3. Choose **Visuals** to change the scene or select **Off** for audio only. You can switch while the music plays.
4. Close the player to keep listening in the notification area. Click the Unda22 icon for the mini player. Adjust playback or volume, stay in a groove or move on. Press Esc or click away to dismiss it. Double-click the icon or choose **Open player** to bring the full player forward. Right-click for the playback menu. If Windows temporarily loses the tray icon, closing the player minimizes it to the taskbar so you can still reopen it. Use **Quit** to stop the performance and exit.

**Windows 1.1 players** start each session in Flow. Choose **Settings → Deep Focus** to thin the lead and soften melodic endings at 120 BPM. Choose **Less melody** to let the current notes ring out and keep just the opening notes of new lead lines. Clear the check mark to return to Flow. During **Stay here**, you can change your selection or switch back to the current mode to cancel. **Release** and **Move on** both apply your latest choice on the next available bar. The name above Blue Hour shows the current mode. An arrow points to the next mode until you hear it. Beside the tempo, queued pairs use **DEEP** for Deep Focus and **LESS** for Less melody. Screen readers announce both full names. While paused, queued changes wait for playback. A bar already in the audio buffer still plays.

Unda22 remembers your window size and position when you quit. It reopens paused. If a display is disconnected, the window returns to an available work area.

**Mute** lets the music keep playing silently. **Unmute** returns to the last volume above zero, even if you reached zero with the slider or arrow keys. If you quit while muted, the player reopens at zero. A muted profile saved by an older version has no remembered level, so its first **Unmute** uses 20%.

With larger text, controls can move onto a second row. Scroll down to reach volume and **Quit**, or use **Ctrl+Q** in the player.

**Blue Hour** names the complete set. The title stays the same as the music changes. The clock next to **Playing** shows hours, minutes and seconds of music in this session. It stops on pause, keeps counting in the tray and starts over when you quit and reopen Unda22.

Hover over **Blue Hour**, **Flow**, the clock, tempo, key or output line for an explanation. To read the same tips with a keyboard, open **Settings → Listening guide**. Use the arrow keys or Page Up and Page Down to scroll. Press Tab to reach **Done**, then Enter to return to the player.

In the player or mini player, hover over **Stay here** or **Move on** to learn what to listen for. The tips and screen reader help change with the buttons. **Move queued** takes priority and locks both buttons until the music changes. If you pause, press **Play** to hear the change.

Changed your mind? Choose **Cancel hold** to keep the set moving or **Keep holding** to undo a release. Music already in the playback buffer will still play. You might hear the echo before the set continues. If the release is already buffered, the next groove will repeat.

The **DJ notes** follow the music in four-bar passages, about eight seconds each. **Now** draws your ear to a part. **Next** might point out a different third note or two notes trading places. Hover over the lines or open **Settings → Listening guide** to see how one passage leads into the next. The guide stays on the passage you opened so you can finish reading.

Try it just before two minutes into an uninterrupted set. Listen for A · C♯ · E on the pluck. After a short rest, the lead picks up those notes over a different bass line. During a hold, listen for the echo, then watch for the first complete four-bar passage. The activity log follows the same changes.

For more time to read, open **Settings → Listening guide**. When DJ notes are on, the guide keeps the current passage at the top while the music continues. Reopen it for fresh notes. This also works in a short window where the two lines are hidden.

**Stay here** and **Move on** take priority over the written continuation. While you hold a passage, the DJ stays with that groove. Pausing keeps your place. DJ notes work offline and you can hide them in **Settings**.

### Choose a visual

Open **Visuals** to switch scenes. Use **Show in** to keep the scene in the player or fill a connected display. When visuals are off, choose a scene to start it on the selected display. Unda22 remembers your scene or **Off**. An enabled scene always starts inside the player on the next launch.

- **Blue Hour** follows the bass, plucks and lead across the eclipse and lake.
- **Hi-Fi Spectrum** measures 24 frequency bands before the volume control.
- **Stereo VU** shows the average rectified level of each channel before volume control. A 1 kHz sine at 0.2 peak amplitude (about −14 dBFS) reads 0 VU. Red indicates a strong passage and does not establish clipping.

In full screen, move the pointer or press a key to reveal **Visuals** and **Exit full screen**. Controls hide after three seconds of inactivity. **Escape** closes the open chooser or exits full screen. Very short windows temporarily hide DJ notes. Enlarge the window to see them again. Visuals use Direct3D 11 and respect the Windows motion setting.

### Startup and About

The Blue Hour eclipse appears on the splash and in the player on first launch. Music waits for **Play**. **Skip** or **Escape** opens the player immediately. Change **Settings → Show splash at startup** to remember your preference. An existing profile keeps its saved choice. Launching a second time brings back the same player.

The splash shows the built-in synthesizer, Windows audio and visual renderer. It lists available Windows outputs and inputs by name. Discovery reads device information only. It leaves the current output alone and never opens a microphone. Long lists advance automatically. If a device scan times out, the player still opens.

**Settings → About Unda22** brings back the eclipse. Select [James Maes](https://kof22.com/about) for the creator profile or [KofTwentyTwo](https://kof22.com/) for the website. Select **Project** to visit the repository or **Credits and licenses** for copyright, the license and dependencies. Both screens identify the version, Git build and UTC package publish date. A source build shows **Unpublished**. The eclipse follows the playing set and uses a quiet idle animation when paused. Turning off Windows animations keeps the image still.

**Settings → Activity log** opens a local timeline. Turn **Follow** off to read an earlier entry while the music continues. Turn it back on to catch up. **Errors only** shows failures together with their technical details. Select **Activity log** again to bring the same window back if you minimized it.

The log lists each available Windows input and output, its role and its configured audio format when available. Discovery runs even if you skip or disable the splash. **Remove personal device names and file paths before sharing log excerpts.**

The log also identifies the Blue Hour seed, tempo, key, musical phrases, controls and playback interruptions. Each output stream shows the source and Windows mix formats. Buffer entries show queued source frames and their duration at stream changes, on underruns and every 30 seconds while active. This queue keeps music ready ahead of playback. It does not measure speaker latency.

### Audio quality

Unda22 generates stereo in 32-bit floating point at 96 kHz by default. For lower CPU use, choose **Settings → Audio quality on next launch → 48 kHz · Hi-Fi**. Use **Ctrl+Q** and reopen the app when ready to start a new session. Changing this preference leaves your current performance alone.

**Source** shows the native synthesis rate. **Windows mix** is the shared audio rate Windows reports for this output. When the rates differ, Windows resamples the music. A higher Windows mix rate by itself adds no detail. Neither number tells you the physical output precision or Bluetooth codec.

Hover over the output line or open **Settings → Listening guide** to see how your rates compare. For example, a 96 kHz source and a 96 kHz Windows mix need no rate conversion. With a 44.1 kHz mix, Windows converts the same source to 44.1 kHz. The guide updates the output advice while you read, even when the DJ notes stay on the passage you opened.

A media key can resume playback on the same output. After sleep or a change of output while paused, playback stays stopped even if you press a media key. Check the selected output in Windows, then press **Play** in Unda22 to use it.

### Installation and updates

Choose either the full Windows Installer package (`.msi`) or Setup for a per-user installation. Both include the runtime and support offline listening. Install one format per channel. For portable use, extract the whole ZIP and open the launcher in its root. All three forms share settings on the same channel. Nightly builds, numbered previews (Dev) and stable releases each have a separate profile and update feed.

To check your exact version, open **Settings → About Unda22**. Windows may show only the numeric version in Installed apps after Setup or an automatic update. For example, Windows can show `1.0.0` for several different previews. About includes the preview or Nightly version, build and publish date.

In a signed installation, choose **Check for updates** from Settings or the notification area. The player reads the public release list at git.kof22.com without signing you in.

If a tray update check shows only the eclipse on a black background, give the current check time to finish. For subsequent checks, double-click the tray icon to open the full player, wait for the controls to appear, then choose **Settings → Check for updates**.

New signed installations check their channel at launch. Unda22 downloads a newer signed installer in the background, verifies its publisher and prepares the update. Choose **Quit** to finish installing. Closing to the tray keeps your session running. To disable automatic downloads, choose **Settings → Automatic update checks → Turn off**. You can always listen offline.

When a download is ready, open **Settings** or right-click the tray icon. Both menus show the version beside **Install now**. Select it to review the update. **Later** keeps the music playing and saves the verified download for when you quit. **Restart and install** rechecks the release, installs it and reopens the player. To finish for the day, choose **Quit**. The tray menu tells you when quitting will also install an update. The player stays closed.

For a manual check, choose **Download** to verify a release while you listen. Choose **Later** to discard the manual download, or **Restart and install** to end the session and apply it.

If **Updater couldn’t start** appears, your session stays open. Select **Done** and choose **Check for updates** again to retry. Unda22 repeats the checks and asks before downloading and restarting. You can also quit when convenient and use a verified offline installer.

If you see **Update needs a manual install** or **Local package conflict** in the activity log, a saved file is blocking this update. Unda22 leaves it untouched. Keep listening until you’re ready to quit. Open [Releases](https://git.kof22.com/KofTwentyTwo/Unda22/releases) and download the latest signed installer for the same channel. Choose the same format you used before, MSI or Setup. **Unda22 Dev** uses numbered previews, **Unda22 Nightly** uses dated builds and **Unda22** uses stable releases. Select **Quit** before running the installer. Never run the conflicting file.

Portable, unsigned and unverified copies use manual updates. Extract a new portable release to a fresh folder. If you prefer to update offline, use a verified installer for the same channel.

If files are missing after an in-app update, Windows Installer may still have the original MSI registered. To repair an MSI installation, choose **Quit** in Unda22, then download and verify the latest signed MSI for the same channel. Run it in the original install location. Choose **Repair** if the installer offers it. Using an older MSI can restore older files.

Reopen **Settings → About Unda22** and compare the full version and build with the release you downloaded. If the version is wrong or audio or visuals are still unavailable, open **Settings → Activity log** and [report the problem](https://git.kof22.com/KofTwentyTwo/Unda22/issues). Remove device names and personal paths before sharing any log excerpts.

Keep a verified previous installer and a backup of your settings. To roll back, quit the player, uninstall it through Windows Settings and run the last compatible signed installer for the same channel. To remove a portable copy, quit and delete its extracted folder.

### Verify your download

1. Open the checksums beside your download on [unda22.com](https://unda22.com/download) or open `SHA256SUMS` on the [release page](https://git.kof22.com/KofTwentyTwo/Unda22/releases) for the same version.
2. In the download folder, open PowerShell. Run `Get-FileHash -Algorithm SHA256 -LiteralPath '.\Unda22-stable.msi'`, replacing the example filename if you chose Setup or the portable ZIP. Compare the **Hash** with the full value next to that filename in the checksum list.
3. Right-click the installer in File Explorer. For a portable copy, extract the verified ZIP and right-click the Unda22 launcher in its top folder. Open **Properties → Digital Signatures**, select **James Maes** and choose **Details**. Windows should confirm the signature is valid.

If the hash differs, the publisher is missing or Windows reports an invalid signature, leave the file unopened and [report the problem privately](../SECURITY.md).

### Troubleshooting

If you see **Audio components are missing or incompatible**, you can still open **Settings → Activity log**. Quit with **Ctrl+Q**. If you installed with Setup, run the verified Setup for the same version and channel again. For an MSI installation, repair or reinstall the verified MSI. For a portable copy, extract the entire ZIP to a fresh folder.

If the player asks you to close and reopen it, use **Ctrl+Q**, then launch it again.

If the music pauses because Windows lost the audio output, look below **Play**. Hover over the message or open **Settings → Listening guide** for details. If the output is busy, close the app using it or select another output. If Windows has no default output, select your headphones or speakers in Sound settings.

After waking the PC or seeing **Check your audio output**, confirm where the music will play. Press **Play** when you're ready. The clock continues from your place in the music and the output line shows the current Windows mix rate.

If a display is unavailable, choose another connected screen. If the scene cannot open, the player returns to audio only and shows a message below the playback status. Try **Visuals** again. If files are missing, reinstall the verified package or extract the complete portable ZIP to a fresh folder.

### Get help

**Settings → Support** opens this guide. [Browse known issues](https://git.kof22.com/KofTwentyTwo/Unda22/issues) or sign in to [report a problem](https://git.kof22.com/KofTwentyTwo/Unda22/issues/new). Include your player version and build, Windows version and the steps to reproduce it. For audio problems, include the source and Windows mix rates. For display problems, include the window size, resolution and display scale.

Remove device names, user names, paths and other personal details from screenshots and log excerpts. [Report security concerns privately](https://git.kof22.com/KofTwentyTwo/Unda22/src/branch/main/SECURITY.md).
