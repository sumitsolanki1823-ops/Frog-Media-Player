---
name: ffmpeg-integration
description: >-
  Use this skill when building FFmpeg or FFprobe CLI wrappers, transcoding presets,
  stderr progress parsers, thumbnail extraction, or hardware encoder detection in
  FrogPlayer.Conversion and FrogPlayer.Metadata.
---

# FFmpeg & FFprobe Integration

## License & Security Boundary

- **Out-of-process only**: Always execute `ffmpeg.exe` and `ffprobe.exe` via `Process` (`UseShellExecute = false`), never P/Invoke GPL libraries.
- **Zero Flag/Shell Injection**: Always populate `ProcessStartInfo.ArgumentList`—never string-interpolate filenames into `Arguments`. Validate input paths with `Path.GetFullPath`.

## Progress Parsing Pattern

Invoke FFmpeg with `-progress pipe:1 -nostats -v warning` to parse structured key/value lines (`out_time_us=...`, `speed=...`, `progress=continue|end`) cleanly instead of fragile regex over console status lines.

## Hardware Encoder Priority

1. Probe `ffmpeg -hide_banner -encoders` once and cache capabilities:
   - NVIDIA: `h264_nvenc`, `hevc_nvenc`, `av1_nvenc`
   - Intel QuickSync: `h264_qsv`, `hevc_qsv`
   - AMD AMF: `h264_amf`, `hevc_amf`
   - Software fallback: `libx264`, `libx265`, `libsvtav1`

See [presets.md](./references/presets.md) for standard Frog Player conversion profiles.
