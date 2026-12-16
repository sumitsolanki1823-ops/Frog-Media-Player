---
description: Automated testing pyramid, deterministic playback fakes, and CI verification standards.
---

# Frog Player Testing Standards

1. **Test Pyramid**:
   - `tests/UnitTests`: Fast (`< 50 ms` per test), zero disk/network/UI dependencies, deterministic clocks (`TimeProvider`).
   - `tests/IntegrationTests`: Real DI container wiring, SQLite/JSON persistence, M3U/PLS round-trips, temp-directory file scanners.
   - `tests/MediaTests`: Subtitle parser corpus (SRT/ASS/VTT/malformed UTF-8), FFmpeg argument builder & progress parser, timecode math.
   - `tests/PerformanceTests`: BenchmarkDotNet micro-benchmarks & allocation checks for DSP, parsing, and indexing hot paths.
   - `tests/UIAutomationTests`: ViewModel state transitions, command `CanExecute` invariants, and Windows UI Automation flows.
2. **No Native Media Dependency in Unit Tests**: Unit tests MUST run cleanly in headless CI without `libvlc.dll` or `ffmpeg.exe` installed, using `IMediaPlaybackEngine` and `IFfmpegProcessRunner` abstractions.
3. **Regression First**: Every bug fix must add a failing regression test before patching production logic.
