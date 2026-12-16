---
name: metadata-and-tagging
description: >-
  Use this skill when extracting media tags, chapter markers, cue sheets,
  codec telemetry, or album/poster cover art in FrogPlayer.Metadata.
---

# Metadata & Tagging

## Extraction Pipeline

1. **Fast Tag Read**: Extract ID3v2 / Vorbis / MP4 atoms (`Title`, `Artist`, `Album`, `TrackNumber`, `ReplayGain`, `EmbeddedArtwork`).
2. **Stream Telemetry**: Probe codec, resolution, HDR color primaries (`BT.2020`, `PQ`/`HLG`), frame rate, bitrate, audio channels, and chapters via `IFfprobeService`.
3. **Cover Art Cache**: Deduplicate album artwork by SHA-256 hash into a bounded LRU disk cache with canonicalized path safety.
