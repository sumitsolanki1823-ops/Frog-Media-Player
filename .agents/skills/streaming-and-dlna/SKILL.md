---
name: streaming-and-dlna
description: >-
  Use this skill when implementing HTTP/HLS/DASH/RTSP network stream playback,
  adaptive buffering telemetry, or DLNA/UPnP/Chromecast discovery and casting in
  FrogPlayer.Streaming.
---

# Streaming & Casting Engine

## Supported Protocols

- **Network Playback**: `http`, `https`, `rtsp`, `rtsps`, HLS (`.m3u8`), MPEG-DASH (`.mpd`).
- **Casting Targets**: DLNA/UPnP MediaRenderer (SSDP discovery), Chromecast (mDNS `_googlecast._tcp`).

## Reliability Rules

1. Validate every remote stream URL scheme before opening (`http`, `https`, `rtsp`, `rtsps` only).
2. Expose explicit network caching/buffer profiles (`LowLatency = 300ms`, `Balanced = 1000ms`, `UnstableNetwork = 3000ms`).
3. Apply exponential backoff with `CancellationToken` for transient HLS segment drops; surface actionable error states instead of infinite spinning.
