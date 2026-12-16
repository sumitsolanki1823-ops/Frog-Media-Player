---
name: libvlcsharp-integration
description: >-
  Use this skill when implementing or debugging LibVLCSharp playback, MediaPlayer
  lifecycle, hardware decoding flags, track selection, or native callback marshaling
  inside FrogPlayer.MediaEngine.
---

# LibVLCSharp Integration

## Critical Safety Rules

1. **Never Call MediaPlayer Inside Its Own Native Callback**:
   LibVLC fires `EndReached`, `EncounteredError`, `PositionChanged`, and `MediaChanged` on internal native C threads. Calling `Stop()`, `Play()`, or `Dispose()` synchronously inside those callbacks causes native deadlocks.
   - **Fix**: Marshal callback notifications onto a dedicated `Channel<PlaybackCallbackEvent>` worker or `ThreadPool.QueueUserWorkItem`.
2. **Isolation**: Keep `LibVLC` and `MediaPlayer` strictly behind `IMediaPlaybackEngine` inside `FrogPlayer.MediaEngine` / `FrogPlayer.VideoEngine`.
3. **Initialization**: Initialize `Core.Initialize()` once at app startup off the first-paint path, specifying explicit `--no-video-title-show` and hardware decode options.
4. **Disposal Order**: Dispose `Media` -> stop & dispose `MediaPlayer` -> dispose `LibVLC` on shutdown.

## Recommended LibVLC Options

- `--avcodec-hw=d3d11va` (with automatic software fallback on failure)
- `--network-caching=1000` (configurable per streaming profile)
- `--audio-resampler=soxr` (high quality resampling when pitch/rate changes)
