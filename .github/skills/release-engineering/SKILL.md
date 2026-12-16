---
name: release-engineering
description: >-
  Use this skill when publishing Frog Player for win-x64 or win-arm64, packaging
  MSIX/installers, verifying native LibVLC/FFmpeg checksums, or bundling
  third-party licenses.
---

# Release Engineering

## Publish Targets

- `win-x64` (primary desktop)
- `win-arm64` (Windows on ARM laptops)

## Release Checklist

1. Run [Verify-Build.ps1](./scripts/Verify-Build.ps1) to confirm clean Release build and all tests pass.
2. Publish `src/FrogPlayer.App/FrogPlayer.App.csproj` (`-c Release -r win-x64 --self-contained false` or self-contained ReadyToRun bundle).
3. Verify `libvlc/` dynamic libraries and `ffmpeg.exe`/`ffprobe.exe` SHA-256 hashes match the pinned manifest.
4. Copy `docs/THIRD-PARTY-LICENSES.md` and `LICENSE` into the package root.
5. Generate `.sha256` checksums for every installer/zip artifact.
