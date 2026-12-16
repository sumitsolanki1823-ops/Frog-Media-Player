---
name: plugin-architecture
description: >-
  Use this skill when designing or implementing an optional FrogPlayer.Plugins
  extension host, AssemblyLoadContext isolation, manifest validation, or UI
  plugin extension points.
---

# Plugin Architecture (Optional Phase 3/4 Module)

## Isolation & Safety Rules

1. **AssemblyLoadContext Isolation**: Load third-party `.NET` extensions in collectible `AssemblyLoadContext` instances so plugins can isolate dependencies and unload cleanly.
2. **Contract Boundary**: Plugins may depend ONLY on `FrogPlayer.Core` and `FrogPlayer.Domain` contracts (`IFrogPlugin`, `IMediaEventBus`)—never on `FrogPlayer.App` internals.
3. **Manifest & Permissions**: Require a `plugin.json` declaring plugin ID, version, minimum host ABI, and explicit requested capabilities (e.g., `metadata-provider`, `subtitle-provider`, `visualizer`).
4. **Failure Containment**: Wrap all plugin hooks in try/catch + timeout guards so a faulty extension never crashes active playback.
