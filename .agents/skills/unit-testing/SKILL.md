---
name: unit-testing
description: >-
  Use this skill when writing xUnit unit tests, integration tests, media parser
  tests, or deterministic playback/audio/playlist test doubles in FrogPlayer tests/.
---

# Unit & Integration Testing in Frog Player

## Test Project Map

- `tests/UnitTests`: Domain, Core, MediaEngine state machine, AudioEngine EQ math, Playlists, Settings.
- `tests/IntegrationTests`: DI host wiring, JSON settings atomic save/load, M3U/PLS disk round-trip, folder scanner.
- `tests/MediaTests`: Subtitle corpus (SRT/VTT/ASS), FFmpeg CLI argument builder & progress parser, timecode formatting.
- `tests/PerformanceTests`: Hot-path latency & allocation tests.
- `tests/UIAutomationTests`: ViewModel commands & state synchronization.

## Rules

- Use `FakeTimeProvider` or deterministic interfaces instead of `Thread.Sleep` / `Task.Delay`.
- Never require `libvlc.dll` or `ffmpeg.exe` in `UnitTests` or `MediaTests`.
- Name tests `Method_Condition_ExpectedBehavior`.

## Run Commands

```powershell
dotnet test FrogPlayer.sln
```
