# Frog Player Engineering Roadmap

## Phase 1 — Core Foundation (v0.1, Current)
- 15-module Clean Architecture solution (`FrogPlayer.sln`) & 5-tier test pyramid
- Deterministic `PlaybackCoordinator` state machine (A-B loop, playback speed `0.25x–4.0x`, resume policy)
- 10-band `ParametricEqualizer` with automatic pre-amp anti-clipping & ReplayGain/LUFS calculation
- SRT / WebVTT / ASS subtitle parsers + `O(log n)` binary-search `SubtitleSynchronizer`
- Incremental folder scanner, M3U serializer, atomic JSON settings, FFmpeg `ArgumentList` command builder
- Dedicated Antigravity `.agents/` rules, 20 domain skills, and 10 specialist agents

## Phase 2 — Native Playback & Fluent Shell (v0.4)
- LibVLCSharp `VideoView` host + transparent WPF overlay window (airspace-safe transport & dual subtitles)
- Windows 11 DWM Mica/Acrylic backdrop, SMTC media keys, Taskbar thumb buttons, sleep prevention
- Live 10-band EQ preset UI, animated waveform/VU meter, and thumbnail timeline scrubbing preview (implemented)
- FFprobe metadata extraction & SHA-256 deduplicated cover art cache

## Phase 3 — Library, Streaming & Conversion Studio (v0.8)
- SQLite persistent library index with debounced `FileSystemWatcher` and smart collections
- Adaptive HLS/DASH/RTSP streaming profiles and DLNA/Chromecast discovery
- Hardware-accelerated FFmpeg batch transcoding queue (NVENC / QuickSync / AMF)

## Phase 4 — Production Release (v1.0)
- `win-x64` & `win-arm64` ReadyToRun builds, MSIX / installer packaging, file associations, Authenticode signing
- Full UI Automation & BenchmarkDotNet CI regression gates
