---
name: video-filters-and-shaders
description: >-
  Use this skill when implementing real-time brightness, contrast, hue, saturation,
  deinterlacing, crop/rotate transforms, or FFT audio spectrum visualizers in
  FrogPlayer.VideoEngine and FrogPlayer.UI.
---

# Video Filters, Shaders & FFT Visualizers

## Real-Time vs Offline Boundary

- **Real-Time Playback**: Only expose live sliders in the UI for adjustments genuinely supported in real time by the active renderer (`LibVLC` `--video-filter=adjust` / deinterlace / aspect / crop / rotate or GPU HLSL pixel shaders). Never claim an offline `-vf` FFmpeg filter is real-time unless wired live.
- **Offline Conversion**: Route heavy filters (`sharpen`, `hqdn3d` denoise, `boxblur`, two-pass palette GIF) through `FrogPlayer.Conversion` FFmpeg filter graphs (`-vf` / `-af`).
- **FFT Audio Visualizer**: Compute FFT magnitudes on a pre-allocated `float[]` buffer off the UI thread and render at `<= 60 Hz` using GPU-composited drawing without per-frame heap allocations.
