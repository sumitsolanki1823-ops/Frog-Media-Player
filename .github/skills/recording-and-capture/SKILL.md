---
name: recording-and-capture
description: >-
  Use this skill when implementing desktop screen capture, microphone/webcam
  recording, or live stream recording via Windows capture APIs or managed
  FFmpeg processes in FrogPlayer.Conversion.
---

# Desktop, Device & Stream Recording

## Implementation Rules

1. **Device & Permission Transparency**: Enumerate audio/video capture devices explicitly, display active recording indicators (`CoralAlert` badge + elapsed timer), and require user-initiated start/stop.
2. **Process Safety**: Use `IFfmpegProcessRunner` with `ProcessStartInfo.ArgumentList` for `gdigrab` / Windows Graphics Capture / `dshow` workflows; send graceful `q` or Ctrl+C / cancellation to finalize MP4/MKV container headers cleanly so recordings are never corrupt.
3. **Stream Recording**: Only record streams where permitted; write to a `.part` temporary file and atomically rename on clean completion.
4. **Resource Limits**: Enforce configurable disk-space minimum check before starting long captures.
