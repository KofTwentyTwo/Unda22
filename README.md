# Unda22

**An endless, original progressive-house performance for deep work.** Press Play, go back to the editor and let a few notes grow into a melody. Open a second screen when you want to see the music move across a dark lake.

[Project board](https://git.kof22.com/KofTwentyTwo/Unda22/projects/3) · [Milestones](https://git.kof22.com/KofTwentyTwo/Unda22/milestones) · [Issue index](docs/Issue-index.md) · [Roadmap](docs/Unda22-roadmap.md) · [Product design](docs/Unda22-design.md)

## Where to start

This repository holds the product plan and the original design studies. Development has yet to begin. There is no Windows build, running pipeline or published release.

1. [Listen to Blue Hour and map its opening](https://git.kof22.com/KofTwentyTwo/Unda22/issues/1). In parallel, [set up the Windows x64 headless harness](https://git.kof22.com/KofTwentyTwo/Unda22/issues/2).
2. [Render 30 original minutes](https://git.kof22.com/KofTwentyTwo/Unda22/issues/9) from a repeatable seed. [Listen while coding](https://git.kof22.com/KofTwentyTwo/Unda22/issues/10) before committing to the full player.
3. If the music holds up, finish live playback, the small Windows player, the optional shader and the [signed release](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31).

Start [branch builds](https://git.kof22.com/KofTwentyTwo/Unda22/issues/11) when the harness exists. The [Windows delivery plan](docs/Windows-delivery.md) maps build checks, signing, automatic releases and recovery to their Gitea issues.

## Release boundary

**1.0 · Press Play** is the only active scope. Windows 11 x64, one sound, one scene and one window. Playback works offline with the visuals off and no model installed. Each subsequent milestone is an independent decision after using the previous release. Other operating systems have no scheduled version.

## Original studies

| Reference | What to use it for |
| --- | --- |
| [24-bit FLAC](docs/aphelion-blue-hour-24bit.flac) · [320 kbps MP3](docs/aphelion-blue-hour-prototype.mp3) | The same 3:12 Blue Hour sketch at 44.1 kHz. Use the lossless copy for level-matched comparisons. The production mix target is 48 kHz. |
| [Browser listening sketch](docs/aphelion-player-prototype.html) | Early synthesis and interaction experiment. The original files retain the working name Aphelion. |
| [Blue Hour shader study](docs/Unda22-shader-study.html) | Three selectable procedural keyframes. This supersedes the early canvas artwork. |

Open the HTML studies locally after cloning or downloading them. The player and shader studies are separate. Keep these reference files fixed so listening and visual reviews share the same baseline.
