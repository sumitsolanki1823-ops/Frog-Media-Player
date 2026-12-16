---
name: media-library-indexing
description: >-
  Use this skill when building incremental folder scanners, FileSystemWatcher
  synchronization, smart collections, or watch-history indexing in FrogPlayer.Library.
---

# Media Library Indexing

## Design Principles

- **Incremental Diffing**: Track `(CanonicalPath, FileSizeBytes, LastWriteUtc)` so unchanged files are skipped in `O(1)` without re-probing.
- **Supported Extensions**: Video (`.mp4`, `.mkv`, `.webm`, `.avi`, `.mov`, `.m4v`, `.ts`), Audio (`.mp3`, `.flac`, `.wav`, `.aac`, `.ogg`, `.opus`, `.m4a`, `.alac`).
- **Watch History & Smart Collections**: Queryable recently played, continue watching (`10s` < position < `95%`), favorites, and 4K/HDR filters.
- **Debounced FileSystemWatcher**: Coalesce rapid file write events (e.g., active downloads) before probing metadata.
