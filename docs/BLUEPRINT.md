# Frog Player — Windows VLC-Style Media Player Blueprint

> Source specification aligned to the Frog Player `.NET 8` / WPF Clean Architecture repository.

## 1. Core Capabilities & Supported Formats
- **Open-source, desktop-first**: Free, portable Windows 10/11 media player with clean modular architecture.
- **Target Codecs & Containers**: MPEG-1/2/4, H.264/AVC, H.265/HEVC, VP9, AV1 video; MP3, AAC, AC-3, FLAC, OGG/Vorbis, Opus, ALAC audio; MP4, MKV, AVI, WebM, MOV, WMV, FLV containers.
- **Disc & Streaming**: DVD-Video, Audio CD, VCD, HTTP/HTTPS, HLS, RTSP, RTP, MMS, SMB/CIFS, DLNA/UPnP (subject to engine build & legal review for encrypted discs such as `libdvdcss`).
- **Advanced Features**: 10-band audio equalizer, FFT music visualizer, video color/crop/deinterlace filters, playlist management, SQLite media library, subtitle sync, hardware decoding, screenshots, and customizable keyboard shortcuts.

## 2. Antigravity Agentic Development Workflow
- Governed by `FrogPlayer/.agents/rules/`, `FrogPlayer/.agents/skills/`, `FrogPlayer/.agents/agents/`, and `FrogPlayer/.agents/mcp_config.json`.
- Recommended Antigravity commands: `/plan`, `/goal`, `/swarm`, `/teamwork`, `/run-workflow`, `/grill-me`, `/boost`.

## 3. Playback Engine & Licensing Boundaries
- **Playback**: `LibVLCSharp` (dynamic linking under `LGPL-2.1+`) + `FFmpeg`/`FFprobe` (out-of-process CLI via `ProcessStartInfo.ArgumentList`).
- **Hardware Acceleration**: DXVA2, D3D11VA, NVIDIA NVDEC/NVENC, Intel Quick Sync, AMD AMF with deterministic software fallback and user settings toggle.
- **Compliance**: Review exact native binaries, GPL vs LGPL flags, and regional codec patent obligations before commercial distribution (see [THIRD-PARTY-LICENSES.md](./THIRD-PARTY-LICENSES.md)).

## 4. Clean, Modern & Animated UI
- **Stack**: `WPF (.NET 8)` + `CommunityToolkit.Mvvm` + Windows 11 DWM Mica/Acrylic backdrops + GPU-composited XAML animations (`Opacity` / `RenderTransform`).
- **Accessibility**: Per-Monitor DPI v2 scaling, high-contrast theme support (`FrogDark`, `FrogLight`, `FrogEmerald`), screen-reader labels (`AutomationProperties.Name`), and customizable hotkeys (`Space`, `Left`/`Right`, etc.).
- **Subtitle Controls**: Track toggle, font/size/color customization, dual subtitles, and real-time delay adjustment.

## 5. Modular Architecture & Data Layer
- **Assemblies (`src/`)**: `Domain`, `Core`, `Infrastructure`, `MediaEngine`, `AudioEngine`, `VideoEngine`, `Subtitles`, `Streaming`, `Library`, `Playlists`, `Metadata`, `Conversion`, `UI`, `Settings`, `App` (plus optional future `Plugins` host).
- **Storage**: SQLite/LiteDB for indexed media library & playlists; atomic JSON for user settings.
- **External Tools**: Controlled `IFfmpegProcessRunner` (and optional user-configured `yt-dlp` where legally/technically appropriate) with strict argument validation, cancellation, and timeout handling.

## 6. Subtitles, Playlists & Media Library
- **Subtitles**: SRT, SSA/ASS, WebVTT, `.sub`, Blu-ray PGS `.sup`; DirectWrite/WPF rendering; binary-search `SubtitleCueIndex` and millisecond timing offset.
- **Playlists & Library**: M3U/M3U8, PLS, XSPF; drag-and-drop; Fisher-Yates shuffle & repeat modes; incremental folder scanner, ID3/tag extraction, cover art cache, and search by title/artist/album.

## 7. Streaming, Filters, Recording & Conversion
- **Streaming**: HTTP/HLS/RTSP/RTP/RTMP/MMS/SMB/DLNA with adaptive buffer profiles (`LowLatency`, `Balanced`, `UnstableNetwork`).
- **Audio/Video Effects**: 10-band EQ, bass/treble, compressor/limiter, loudness normalization (ReplayGain / EBU R128), brightness/contrast/hue/saturation/sharpen/blur/rotate/crop/flip/deinterlace, FFT spectrum visualizer.
- **Recording & Convert/Save**: Desktop/mic/webcam capture; FFmpeg batch converter wizard with High/Medium/Low presets (`MP4`, `MKV`, `WebM`, `FLAC`, `MP3`, `OGG`).

## 8. Performance, Security, Packaging & QA
- **Security**: Treat all media, subtitles, playlists, metadata, and stream URLs as untrusted input; `ArgumentList`-only process invocation; path canonicalization.
- **Packaging**: 64-bit (`win-x64`) & ARM64 (`win-arm64`) Windows MSIX/installer with Authenticode signing and verified GitHub Releases updates.
- **Testing**: 5-tier test pyramid (`UnitTests`, `IntegrationTests`, `MediaTests`, `PerformanceTests`, `UIAutomationTests`) plus malformed-media resilience tests.
- **Compatibility Honesty**: Publish verified capabilities in [COMPATIBILITY.md](./COMPATIBILITY.md) rather than claiming universal playback across every format.
