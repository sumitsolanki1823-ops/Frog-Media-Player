# Frog Player — Tested Format & Capability Compatibility Matrix

> Frog Player never claims universal support for every media file. Playback and transcoding depend on the active `LibVLC` / `FFmpeg` build, GPU drivers, OS codecs, and licensing configuration. Only features verified in automated tests or integration checks are marked **Verified**.

## Status Legend
- **Verified (Engine Logic / Parser)**: Tested in `FrogPlayer.sln` automated suites (`UnitTests`, `IntegrationTests`, `MediaTests`, `PerformanceTests`, `UIAutomationTests`).
- **Planned (Native Wiring)**: Interfaces or architecture exist; native `LibVLCSharp` / `FFmpeg.exe` / UI wiring scheduled in `ROADMAP.md`.

## 1. Subtitle Formats
| Format | Extension | Status | Notes |
|---|---|---|---|
| SubRip | `.srt` | **Verified (Parser)** | BOM stripping, CRLF/LF, `<script>` sanitization, `SubtitleCueIndex` lookup |
| WebVTT | `.vtt` | **Verified (Parser)** | `WEBVTT` / `NOTE` header skipping, `MM:SS.mmm` and `HH:MM:SS.mmm` |
| SubStation Alpha | `.ass` / `.ssa` | **Verified (Parser)** | `[Events]` dialogue extraction, `{...}` override tag stripping |
| MicroDVD / SubViewer | `.sub` | **Planned** | Scheduled for Phase 2 subtitle parser expansion |
| Blu-ray PGS | `.sup` | **Planned** | Handled via LibVLC native SPU bitmap overlay |

## 2. Playlist Formats
| Format | Extension | Status | Notes |
|---|---|---|---|
| Extended M3U | `.m3u` / `.m3u8` | **Verified (Serializer)** | `#EXTINF` duration/title, relative path resolution, unsafe URI filtering |
| PLS | `.pls` | **Verified (Serializer)** | `[playlist]` File/Title/Length parsing & serialization |
| XSPF | `.xspf` | **Verified (Serializer)** | `DtdProcessing.Prohibit` XXE-safe XML track parsing & serialization |

## 3. Audio DSP & Playback Controls
| Feature | Status | Notes |
|---|---|---|
| State Machine (`Open`, `Play`, `Pause`, `Stop`, `Seek`) | **Verified (Logic)** | `PlaybackCoordinator` + `IMediaEventBus` |
| A-B Loop & Speed (`0.25x–4.0x`) | **Verified (Logic)** | Atomic loop wrap & clamped playback rate |
| 10-Band Parametric EQ (`±12 dB`) | **Verified (Logic)** | ISO bands + automatic pre-amp anti-clipping headroom |
| ReplayGain / EBU R128 (`-18 LUFS`) | **Verified (Logic)** | Clamped linear gain calculation |
| Live LibVLC Audio/Video Output | **Integrated (MVP)** | `LibVlcPlaybackEngine` + `LibVLCSharp.WPF.VideoView` (`VideoLAN.LibVLC.Windows` 3.0.24) |
| Live SRT/VTT/ASS Overlay & Delay | **Verified (ViewModel + Parser)** | `SubtitleOverlayViewModel` + sidecar auto-detection + `G`/`H` (`±50ms`) delay |
| FFT Spectrum Visualizer | **Planned** | Phase 2/3 audio tap + GPU canvas |

## 4. Audio/Video Containers, Codecs & Hardware Acceleration
| Capability | Status | Notes |
|---|---|---|
| Audio decode (MP3, AAC, ALAC, FLAC, Vorbis, Opus, WMA, AC-3, E-AC-3, DTS, APE, WavPack, TTA) | **Bundled (LibVLC)** | Windows runtime includes VLC's FFmpeg, FLAC, mpg123, Opus, Vorbis, and related decoder plugins; support can vary by profile and stream. |
| Audio containers (WAV, AIFF, AU, CAF, VOC, Ogg, FLAC) | **Bundled (LibVLC)** | VLC demux plugins are included in the published runtime. |
| Video containers (MP4/M4A, MKV, AVI, MOV, WebM, FLV, MPEG/TS/MTS/M2TS, VOB, WMV, 3GP) | **Bundled (LibVLC)** | Container support does not guarantee every codec combination; encrypted/DRM media is not supported. |
| MIDI and tracker audio | **Bundled with limitation** | FluidSynth and tracker plugins are included; MIDI playback may require an available soundfont. |
| Hardware Decode Policy (`Auto -> D3D11VA -> DXVA2 -> Software`) | **Verified (Policy)** | `VideoPipelinePolicy` fallback state transitions |
| FFprobe JSON Telemetry (`width`, `height`, `fps`, HDR transfer) | **Verified (Parser)** | `FfprobeMetadataParser` (`smpte2084` / `arib-std-b67`) |
| FFmpeg CLI `ArgumentList` & `-progress` Parser | **Verified (Builder/Parser)** | Zero-shell-injection argument builder + `out_time_us` progress |
| H.264, HEVC, VP9, AV1 Native Decode (`LibVLC`) | **Bundled (LibVLC)** | Native codec plugins are included in the Windows publish output; not every bitstream/profile is guaranteed. |

## 5. Streaming Protocols & OS Targets
| Target | Status | Notes |
|---|---|---|
| Stream URI Validation (`http`, `https`, `rtsp`, `rtsps`) | **Verified (Validator)** | Rejects `javascript:`, `file://`, and malformed URIs |
| Windows 10/11 (`win-x64`) | **Verified (Build/Test)** | `.NET 8.0-windows` WPF target + PerMonitorV2 DPI manifest |
| Windows on ARM (`win-arm64`) | **Planned** | Publish & CI matrix validation in `build/` |
