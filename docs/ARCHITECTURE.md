# Frog Player Architecture

Frog Player is a modular **.NET 8 / WPF** Windows 11 desktop media player designed around **Clean Architecture** and strict engine isolation.

## Dependency Graph

```mermaid
flowchart TD
    App["FrogPlayer.App (Composition Root / WPF Shell)"] --> UI["FrogPlayer.UI (MVVM ViewModels & Fluent Controls)"]
    App --> Media["FrogPlayer.MediaEngine"]
    App --> Infra["FrogPlayer.Infrastructure"]
    App --> Library["FrogPlayer.Library"]
    App --> Metadata["FrogPlayer.Metadata"]
    App --> Conversion["FrogPlayer.Conversion"]
    App --> Streaming["FrogPlayer.Streaming"]
    App --> Settings["FrogPlayer.Settings"]

    UI --> Media
    UI --> Audio["FrogPlayer.AudioEngine"]
    UI --> Video["FrogPlayer.VideoEngine"]
    UI --> Subs["FrogPlayer.Subtitles"]
    UI --> Playlists["FrogPlayer.Playlists"]
    UI --> Settings

    Media --> Audio
    Media --> Video
    Media --> Subs
    Media --> Playlists
    Media --> Core["FrogPlayer.Core"]
    Media --> Domain["FrogPlayer.Domain"]

    Audio --> Core
    Video --> Core
    Subs --> Core
    Playlists --> Core
    Streaming --> Core
    Settings --> Core
    Infra --> Core
    Library --> Infra
    Metadata --> Infra
    Conversion --> Infra
    Core --> Domain
```

## Key Architectural Decisions

1. **Zero UI Leakage**: Only `FrogPlayer.App` and `FrogPlayer.UI` target `net8.0-windows` with WPF. All 13 domain/engine/infrastructure assemblies target pure `net8.0`.
2. **Native Media Isolation**: LibVLCSharp and FFmpeg process invocations are isolated behind `IMediaPlaybackEngine`, `IFfmpegProcessRunner`, and `IVideoRenderer` so all business logic and state machines are 100% testable in headless CI.
3. **Cross-Module Events**: State transitions propagate via `IMediaEventBus` (`InMemoryMediaEventBus`), preventing cyclic assembly references.
4. **License Isolation**: LibVLC remains dynamically linked (`LGPL-2.1+`) and FFmpeg/FFprobe run out-of-process via `ProcessStartInfo.ArgumentList`.
