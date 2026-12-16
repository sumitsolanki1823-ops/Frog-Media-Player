---
description: Clean Architecture boundaries, dependency direction, and modular assembly isolation for Frog Player.
---

# Frog Player Architecture Rules

## Dependency Direction (Strict DAG)

```
FrogPlayer.App
  ├── FrogPlayer.UI ───────────┐
  ├── FrogPlayer.MediaEngine ──┼──▶ FrogPlayer.Core & FrogPlayer.Domain
  ├── FrogPlayer.AudioEngine ──┤
  ├── FrogPlayer.VideoEngine ──┤
  ├── FrogPlayer.Subtitles ────┤
  ├── FrogPlayer.Streaming ────┤
  ├── FrogPlayer.Library ──────┤
  ├── FrogPlayer.Playlists ────┤
  ├── FrogPlayer.Metadata ─────┤
  ├── FrogPlayer.Conversion ───┤
  ├── FrogPlayer.Settings ─────┤
  └── FrogPlayer.Infrastructure┘
```

## Non-Negotiable Rules

1. **Zero UI Coupling in Domain/Engines**: `FrogPlayer.Domain`, `FrogPlayer.Core`, `FrogPlayer.MediaEngine`, `FrogPlayer.AudioEngine`, `FrogPlayer.Subtitles`, `FrogPlayer.Library`, `FrogPlayer.Playlists`, `FrogPlayer.Metadata`, `FrogPlayer.Conversion`, and `FrogPlayer.Settings` MUST NEVER reference `System.Windows.*` (WPF), `PresentationFramework`, or `FrogPlayer.UI`.
2. **Engine Isolation**: `LibVLCSharp` and `FFmpeg` process wrappers belong strictly inside `FrogPlayer.MediaEngine`, `FrogPlayer.VideoEngine`, `FrogPlayer.Conversion`, and `FrogPlayer.Metadata` adapters—never leaked as raw types in `FrogPlayer.Domain` or ViewModels.
3. **Composition Root**: Only `FrogPlayer.App` configures the DI container (`Microsoft.Extensions.DependencyInjection`). Other assemblies expose clean `AddFrogPlayer<Module>()` extension methods.
4. **Cross-Module Events**: Modules communicate via immutable domain events / `IMediaEventBus` contracts in `FrogPlayer.Core`, never via direct concrete references between sibling feature assemblies.
5. **Deterministic Disposal**: Any type wrapping native handles (LibVLC `MediaPlayer`, FFmpeg `Process`, COM/WASAPI audio devices, `HwndHost`) MUST implement `IDisposable` or `IAsyncDisposable` safely with idempotent `Dispose()`.
