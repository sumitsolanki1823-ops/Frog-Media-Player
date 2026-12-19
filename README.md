<p align="center">
  <img src="assets/branding/FrogPlayerIcon.png" alt="Frog Player app icon: an engraved frog on a blue tile" width="144">
</p>

<h1 align="center">Frog Player</h1>

<p align="center"><strong>A Powerful, Modern Media Player for Windows.</strong></p>

<hr>

<p align="center">
  <a href="https://github.com/sumitsolanki1823-ops/Frog-Media-Player/actions/workflows/windows-release.yml">
    <img src="https://github.com/sumitsolanki1823-ops/Frog-Media-Player/actions/workflows/windows-release.yml/badge.svg?branch=main" alt="Windows Release Build workflow status">
  </a>
  <a href="https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/latest">
    <img src="https://img.shields.io/github/v/release/sumitsolanki1823-ops/Frog-Media-Player?style=flat-square&label=latest%20release" alt="Latest GitHub release">
  </a>
  <a href="Directory.Build.props">
    <img src="https://img.shields.io/badge/project%20version-0.1.0-blue?style=flat-square" alt="Project version 0.1.0">
  </a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0A7A40?style=flat-square" alt="Platform: Windows 10 and 11, x64">
  <a href="#license">
    <img src="https://img.shields.io/badge/license-not%20specified-lightgrey?style=flat-square" alt="Project license not specified">
  </a>
  <a href="https://github.com/sumitsolanki1823-ops/Frog-Media-Player/stargazers">
    <img src="https://img.shields.io/github/stars/sumitsolanki1823-ops/Frog-Media-Player?style=flat-square" alt="GitHub stars">
  </a>
  <a href="https://github.com/sumitsolanki1823-ops/Frog-Media-Player/issues">
    <img src="https://img.shields.io/github/issues/sumitsolanki1823-ops/Frog-Media-Player?style=flat-square" alt="Open GitHub issues">
  </a>
</p>

<p align="center">
  <a href="#features">Features</a> |
  <a href="#screenshots">Screenshots</a> |
  <a href="#installation">Installation</a> |
  <a href="#documentation">Documentation</a> |
  <a href="#roadmap">Roadmap</a> |
  <a href="#contributing">Contributing</a>
</p>

<p align="center">
  <img src="docs/assets/banner.png" alt="Frog Player promotional banner with the original frog app icon, product name and an abstract green audio visualizer; the visualizer is artwork, not an app screenshot" width="100%">
</p>

## About Frog Player

Frog Player is a Windows desktop media player built with **.NET 8**, **WPF**,
and **LibVLCSharp**. Its modular design brings playback, playlists, subtitles,
media-library tools, and configurable audio/video controls together in one
native desktop application.

The project version below comes from `Directory.Build.props`. GitHub release
tags are managed separately, so a release tag and the source project version
may not match.

## Why Frog Player?

- **A native Windows experience** - WPF interface, keyboard shortcuts, drag and
  drop, and a compact fullscreen controller.
- **Useful playback controls** - seek, playback speed, playlists, repeat,
  shuffle, subtitle timing, and track selection.
- **Tunable playback** - themes, caching and hardware-decoding settings, plus
  audio and video effects.
- **Modular internals** - playback, UI, settings, library, streaming, and
  conversion responsibilities are separated across solution projects.

## Features

These are capabilities represented in the current application and source.
Codec and network support still depends on the bundled LibVLC build, media
content, and any required external tools.

| Area | Available now |
|---|---|
| Playback | Local media and network-stream entry points; play/pause, seeking, speed controls, fullscreen, and frame stepping |
| Playlists | Queue drawer, next/previous, shuffle/repeat, and M3U/M3U8, PLS, and XSPF parsing/serialization |
| Subtitles | SRT, WebVTT, and ASS/SSA parsing, subtitle tracks, and timing adjustment |
| Audio | 10-band equalizer, presets, audio-device selection, and effects controls |
| Video | Track and stream-quality menus, aspect/crop/scale controls, transforms, filters, and snapshots |
| Preferences | Cobalt, Dark, Light, and Emerald themes; resume behavior, buffering, hardware decoding, and other settings |
| Library | SQLite-backed media library and incremental folder scanning |
| Conversion | FFmpeg-based conversion presets; FFmpeg/FFprobe are external tools |

### Supported Media Formats

These extensions are recognized by the application's media classifier; they
are **not a promise that every codec or file will play**. Actual playback
depends on the LibVLC build and the media itself.

| Type | Recognized extensions |
|---|---|
| Video | `.mp4`, `.mkv`, `.webm`, `.avi`, `.mov`, `.m4v`, `.ts`, `.wmv`, `.flv` |
| Audio | `.mp3`, `.flac`, `.wav`, `.aac`, `.ogg`, `.opus`, `.m4a`, `.alac`, `.wma` |
| Playlists | `.m3u`, `.m3u8`, `.pls`, `.xspf` |
| Subtitles | `.srt`, `.vtt`, `.ass`, `.ssa` |

See the [compatibility matrix](docs/COMPATIBILITY.md) for verified parser and
engine status. Formats marked planned there are not presented as implemented
here.

## Screenshots

There are no application screenshot files in the repository yet. The banner
above is original promotional artwork, not a screenshot or a mockup of the
player UI. A screenshot gallery will be added when genuine captures are
available.

## Installation

### Windows x64 installer

Open the [latest GitHub release](https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/latest)
and download `setup-frogplayer-win64.exe` when it is included in the release.
Check the release notes and verify the file's publisher/signature before
running it. A valid signature does not guarantee immediate Microsoft
SmartScreen reputation.

### Download from Uptodown

<p align="center">
  <a href='https://frog-media-player.en.uptodown.com/windows' title='Download Frog Media Player'>
    <img src='https://stc.utdstc.com/img/mediakit/download-gio-big-b.png' alt='Download Frog Media Player'>
  </a>
</p>

### Build from source

Requirements: Windows 10/11 x64 and the .NET 8 SDK. To build and run the
application from the repository root:

```powershell
dotnet restore .\FrogPlayer.sln
dotnet run --project .\src\FrogPlayer.App\FrogPlayer.App.csproj
```

For a signed installer and portable archive, see
[Windows Code Signing](docs/WINDOWS-CODE-SIGNING.md). Release signing requires
a trusted code-signing certificate and publisher configuration; ordinary local
builds and tests do not. Tagged GitHub releases sign and verify their artifacts
using protected secrets; if signing is not configured, the release job fails
instead of publishing unsigned artifacts.

## Quick Start

1. Launch Frog Player.
2. Choose **Open File** (`Ctrl+O`), **Open Network Stream** (`Ctrl+N`), or drag
   a supported media file into the player.
3. Use the transport controls or keyboard shortcuts. Press `F` to enter
   fullscreen and `Esc` to exit.
4. Open **Tools > Preferences** (`Ctrl+P`) or **Audio > Equalizer & Effects**
   (`Ctrl+E`) to explore the available controls.

Shortcut details are available from **Help > Keyboard Shortcuts** in the app.

## System Requirements

- **Operating system:** Windows 10 or Windows 11, x64.
- **Building from source:** .NET 8 SDK (the repository pins SDK `8.0.426` in
  `global.json`).
- **Portable/release packages:** designed to be self-contained; no separate
  .NET runtime installation is intended.
- **Optional tools:** FFmpeg/FFprobe for conversion and related media
  utilities. The project includes `yt-dlp.exe` for supported stream
  resolution workflows.

## Technology Stack

- C# 12 and .NET 8
- WPF and `CommunityToolkit.Mvvm`
- LibVLCSharp.WPF with VideoLAN.LibVLC.Windows
- SQLite for the media-library store; JSON-backed user settings
- FFmpeg/FFprobe as external processes for conversion and metadata utilities
- Five test projects: Unit, Integration, Media, Performance, and UI Automation

## Architecture

The WPF application is the composition root. UI view models coordinate
separate playback, audio, video, subtitle, streaming, conversion, library,
playlist, and settings modules. Core/domain contracts and an in-memory event
bus keep module dependencies explicit.

```text
WPF App
|-- UI / MVVM
|-- Media, Audio, Video, and Subtitle engines
|-- Streaming, Conversion, Library, and Playlists
|-- Settings and Infrastructure
\-- Core and Domain
```

Read the [architecture overview](docs/ARCHITECTURE.md) for the dependency graph
and design decisions.

## Roadmap

The following items are **planned**, not current feature claims:

- Validate and package Windows on ARM (`win-arm64`).
- Expand adaptive streaming profiles and network-device discovery (DLNA/UPnP
  and Chromecast).
- Extend conversion into a hardware-accelerated batch queue.
- Continue expanding automated UI coverage and verified format support.

See the [engineering roadmap](docs/ROADMAP.md) and
[compatibility matrix](docs/COMPATIBILITY.md) for detail and status.

## Frequently Asked Questions

### Does every listed format play?

No. The extension list describes file types the app recognizes. Playback
depends on the codecs and plugins in the LibVLC build; see the compatibility
matrix.

### Does Frog Player require .NET to be installed?

The self-contained release packages are intended to include the runtime.
Building from source requires the .NET 8 SDK.

### Is Windows on ARM supported?

The published build target is currently `win-x64`. ARM64 packaging and
validation are planned.

### Why is there no screenshot gallery?

No screenshot assets are committed yet. The README does not substitute
illustrations or mockups for real application screenshots.

### Is the project licensed?

There is currently no project-level `LICENSE` file. Until the project owner
chooses and adds one, no open-source reuse license should be assumed. The
third-party notices cover dependencies only.

## Contributing

Contributions should describe the change and include focused tests where
appropriate. Start with the [contribution guide](CONTRIBUTING.md), then run:

```powershell
dotnet restore .\FrogPlayer.sln
dotnet build .\FrogPlayer.sln -c Release --no-restore
dotnet test .\FrogPlayer.sln -c Release
dotnet format .\FrogPlayer.sln --verify-no-changes
```

Please do not commit signing certificates, passwords, private keys, or other
secrets.

## Documentation

- [User guide](docs/USER_GUIDE.md)
- [Feature matrix](docs/FEATURES.md)
- [Compatibility matrix](docs/COMPATIBILITY.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Roadmap](docs/ROADMAP.md)
- [Brand guidelines](assets/branding/BRANDING.md)
- [Windows code signing and release](docs/WINDOWS-CODE-SIGNING.md)
- [Third-party notices](docs/THIRD-PARTY-LICENSES.md)

## License

No project license is currently declared in this repository. The
[third-party license notes](docs/THIRD-PARTY-LICENSES.md) describe external
components and do not license Frog Player's original source code. Add a
project-level `LICENSE` before advertising the repository as an open-source
release.

## Acknowledgements

Frog Player builds on the work of the .NET and WPF teams,
[LibVLCSharp](https://github.com/videolan/libvlcsharp),
[VideoLAN LibVLC](https://www.videolan.org/vlc/libvlc.html),
[FFmpeg](https://ffmpeg.org/),
[CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), and
[yt-dlp](https://github.com/yt-dlp/yt-dlp). See
[third-party notices](docs/THIRD-PARTY-LICENSES.md) for the project's current
dependency and licensing notes.
