# Unda22

**Endless music for your flow state.**

**100% local, 100% open source, 100% free and 100% private.** Music generation and playback work offline. [Privacy policy](https://unda22.com/privacy)

Press Play and get back to what you were doing. A steady beat settles in. A few notes come back as a melody, the bass opens up, and the music keeps moving without a break between tracks. Unda22 creates the whole performance on your PC as you listen.

When a groove feels right, choose **Stay here**. When you want a change, choose **Move on**. Or leave the player in the tray and let the music carry you deeper into flow.

Blue Hour starts in **Flow**. Choose **Deep Focus** for a softer lead or **Less melody** for more space between phrases. Your directions shape the current session. [Learning from past sessions](https://git.kof22.com/KofTwentyTwo/Unda22/issues/60) is a longer-term idea without a release date.

[Listen to Blue Hour · 3:12 MP3](https://git.kof22.com/KofTwentyTwo/Unda22/raw/branch/main/docs/aphelion-blue-hour-prototype.mp3) · [Download the lossless FLAC](https://git.kof22.com/KofTwentyTwo/Unda22/raw/branch/main/docs/aphelion-blue-hour-24bit.flac) · [Windows releases](https://git.kof22.com/KofTwentyTwo/Unda22/releases)

![Unda22 Windows preview with the Blue Hour eclipse reflecting on the lake, DJ notes and playback controls](docs/blue-hour-player.png)

## Install Unda22 on Windows 11 x64

**[Download Unda22 1.2.1 · Windows Installer (MSI)](https://git.kof22.com/KofTwentyTwo/Unda22/releases/download/v1.2.1/Unda22-stable.msi)** · [Setup (EXE)](https://git.kof22.com/KofTwentyTwo/Unda22/releases/download/v1.2.1/Unda22-stable-Setup.exe) · [Portable ZIP](https://git.kof22.com/KofTwentyTwo/Unda22/releases/download/v1.2.1/Unda22-stable-Portable.zip)

[Release notes](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.2.1) · [SHA-256 checksums](https://git.kof22.com/KofTwentyTwo/Unda22/releases/download/v1.2.1/SHA256SUMS) · [Verify your download](docs/Windows-player.md#verify-your-download) · [All Windows downloads](https://unda22.com/download)

Choose one signed installer, **MSI** or **Setup**. Both install **Unda22** for your Windows account.

The player works offline. When you're online, an installed copy checks for stable updates at startup unless you [turn off automatic downloads](docs/Windows-player.md#installation-and-updates). Choose **Settings → Check for updates** to check manually. Choose **Quit** to install a ready update. Closing the window keeps the music playing in the tray.

Moving from **Unda22 Dev** or **Unda22 Nightly**? Quit the preview and install the stable edition once. Open **Settings → About Unda22** to confirm the installed version. Each edition keeps its own settings and receives updates from its own channel.

For a portable copy, extract the whole ZIP to a fresh folder and open **Unda22.exe**. Download a fresh ZIP to update.

### Other builds

[Browse signed releases](https://git.kof22.com/KofTwentyTwo/Unda22/releases)

**Unda22 Nightly** gives testers the latest verified changes. Nightly, numbered previews and stable releases each keep their own settings and receive updates only from their own channel.

## Apple previews

The [Mac player](docs/Mac-player.md) and the [iPhone and iPad app](mobile/README.md) are available to invited testers through TestFlight as 1.2 (7). Both use the same music engine as Windows. There’s no public Apple download yet.

## How to use Unda22

- **Windows 1.1 players** offer **Deep Focus** and **Less melody** in Settings. Choose one to soften or thin out the lead. Clear it to return to Flow at the same tempo.
- **Play** starts Blue Hour. **Stay here** echoes the current chord, then repeats the groove with small variations. Choose **Release** to let it move forward again.
- **Move on** brings in a new bass line and higher melody for eight bars. Both controls wait for the next available bar, usually two to four seconds.
- **Now** points out a part to follow. **Next** describes what the DJ has lined up. Hover over either line for the notes and the bass underneath. Open **Settings → Listening guide** to keep that passage on screen while the music moves on. You can turn DJ notes off in **Settings**.
- The eclipse appears inside the player on first launch. **Visuals** remembers your last choice, including **Off**. Switch between the Blue Hour eclipse, a 24-band Hi-Fi Spectrum and twin Stereo VU meters. Use **Show in** to keep the scene in the player or fill another display. Press **Esc** to leave full screen.
- Close the window to keep listening in the tray. Click the tray icon for the mini player, double-click for the full player or right-click for the menu. Press **Ctrl+Q** to quit.

The player generates 32-bit floating-point stereo at **96 kHz** by default. Pick **48 kHz** in Settings for lower CPU use on the next launch. **Source** is the rate the music is generated at. **Windows mix** is the rate Windows uses for your current output.

## Help and feedback

[Get support](https://unda22.com/support), [read the Windows player guide](docs/Windows-player.md), [report an issue](https://git.kof22.com/KofTwentyTwo/Unda22/issues/new) or [explore the roadmap](docs/Unda22-roadmap.md). When reporting a problem, include the version and build from **Settings → About Unda22** and what you were doing. Please remove personal details, including device names, from screenshots and log excerpts. [Report security concerns privately](SECURITY.md).

Created by [James Maes](https://kof22.com/about) · [KofTwentyTwo](https://kof22.com/). [MIT license](LICENSE) · [Contribute](CONTRIBUTING.md)

## Build from source

On Windows 11 x64, use Visual Studio 2026 with MSVC v145, Windows SDK 10.0.26100.0 and CMake 4.2.3. Run `cmake --workflow --preset windows-x64` from the repository root to build and test the native engine. See the [build guide](BUILDING.md) for the exact toolchain. The Windows player also requires .NET 10 and the Windows App SDK.

**Tier** · Product · [Security practices and open work](docs/security/best-practices.md) · [KofTwentyTwo standards v1.2.1](https://git.kof22.com/KofTwentyTwo/standards/src/tag/v1.2.1)
