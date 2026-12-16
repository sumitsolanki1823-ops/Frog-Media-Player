# Frog Player Feature Matrix

| Category | Capabilities |
|---|---|
| **Playback Engine** | MKV, MP4, WebM, AVI, MOV, FLAC, MP3, Opus, ALAC; A-B loop; `0.25x–4.0x` speed; resume playback; gapless queue |
| **Video Pipeline** | D3D11VA / DXVA2 hardware decoding with software fallback; aspect ratio, zoom, `90°` rotation, HDR tone-mapping |
| **Audio DSP** | 10-band ISO parametric EQ (`±12 dB`), built-in presets, clipping-safe pre-amp, ReplayGain / EBU R128 (`-18 LUFS`) |
| **Subtitle Engine** | SRT, WebVTT, ASS/SSA parsing; `O(log n)` active cue lookup; dual-subtitle support; ms timing offset & script sanitization |
| **Playlists & Library** | M3U/M3U8 import & export, Fisher-Yates shuffle preserving current track, incremental folder diffing |
| **Streaming & Casting** | HTTP/HTTPS/RTSP/HLS validation, buffer latency profiles, DLNA/UPnP & Chromecast target abstraction |
| **Conversion Studio** | Out-of-process FFmpeg presets (`mp4-h264-web`, `mkv-hevc`, `webm-vp9`, `flac`, `mp3`), real-time progress parsing |
| **Fluent UI & Themes** | `FrogDark`, `FrogLight`, and `FrogEmerald` themes, reduced-motion awareness, keyboard & accessibility support |
