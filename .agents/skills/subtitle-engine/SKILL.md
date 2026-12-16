---
name: subtitle-engine
description: >-
  Use this skill when implementing or fixing SRT, ASS/SSA, WebVTT subtitle parsers,
  encoding detection, timing offset sync, or dual-subtitle lookup in FrogPlayer.Subtitles.
---

# Subtitle Engine

## Supported Formats

- **SubRip (`.srt`)**: Sequential index (optional tolerant recovery), `HH:MM:SS,mmm --> HH:MM:SS,mmm` (also accept `.` separator), multi-line cues, basic `<b>/<i>/<u>` tag preservation or stripping.
- **WebVTT (`.vtt`)**: `WEBVTT` header, optional cue IDs, `MM:SS.mmm` or `HH:MM:SS.mmm` timestamps, cue settings ignored safely.
- **ASS/SSA (`.ass`, `.ssa`)**: `[Events]` `Dialogue:` rows, strip `{...}` override tags for plain-text overlay mode while preserving raw styled track for LibVLC native renderer.

## Timing & Lookup Rules

1. Sort parsed cues by `Start` ascending after parsing.
2. Lookup active cues at `position + subtitleOffset` using binary search (`O(log n)`), supporting overlapping cues (e.g., speaker A + speaker B or dual-language tracks).
3. Clamp shifted timestamps at `TimeSpan.Zero` (never emit negative cue start/end).
4. Strip `<script>` or unsafe markup before rendering in WPF overlays.
