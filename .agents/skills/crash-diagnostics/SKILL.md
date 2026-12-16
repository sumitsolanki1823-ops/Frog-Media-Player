---
name: crash-diagnostics
description: >-
  Use this skill when implementing structured crash reporting, unhandled exception
  capture, diagnostic log bundle export, or playback telemetry snapshots in
  FrogPlayer.Infrastructure and FrogPlayer.App.
---

# Crash Diagnostics & Support Bundles

## Capture Boundaries

1. Hook `AppDomain.CurrentDomain.UnhandledException`, `DispatcherUnhandledException`, and `TaskScheduler.UnobservedTaskException` in `FrogPlayer.App`.
2. Write redacted rolling diagnostic logs (OS build, .NET version, GPU/audio adapter name, active playback state, anonymized error stack) to `%LOCALAPPDATA%\FrogPlayer\logs\`.
3. Never include full user file paths or private network stream tokens in exported support bundles without user-visible redaction/preview.
