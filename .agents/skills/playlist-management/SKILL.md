---
name: playlist-management
description: >-
  Use this skill when implementing M3U, M3U8, PLS, or XSPF playlist parsers,
  smart playlists, Fisher-Yates shuffle queues, or up-next queue reordering in
  FrogPlayer.Playlists.
---

# Playlist & Queue Management

## Format Support

- **M3U / M3U8**: Parse `#EXTM3U`, `#EXTINF:<duration>,<title>`, relative & absolute paths, UTF-8 BOM safe.
- **PLS**: Parse `[playlist]`, `FileN=`, `TitleN=`, `LengthN=`, `NumberOfEntries=`.
- **XSPF**: XML Shareable Playlist Format with strict DTD/entity-expansion disabled (`DtdProcessing.Prohibit`).

## Queue & Shuffle Invariants

- **Repeat Modes**: `None`, `RepeatOne`, `RepeatAll`.
- **Non-Repeating Shuffle**: Build a Fisher-Yates permutation seeded cleanly while keeping the currently playing item at index 0 of the active shuffle history so `Previous` works predictably.
