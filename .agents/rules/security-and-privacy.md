---
description: Security, untrusted media handling, path traversal defense, and telemetry privacy rules.
---

# Frog Player Security & Privacy Rules

1. **Untrusted Media & Subtitle Inputs**: Treat all `.mkv`, `.mp4`, `.m3u8`, `.srt`, `.ass`, ID3 tags, and network stream URLs as untrusted external input.
   - Strip or neutralize HTML/script payloads in subtitle/metadata text before rendering.
   - Restrict M3U/PLS playlist external URL schemes strictly to `http://`, `https://`, `rtsp://`, or validated local paths; reject `file://` traversal escaping root or `javascript:`/`cmd:` schemes.
2. **FFmpeg Argument Safety**: Never concatenate raw filenames into shell strings (`UseShellExecute = true`). Always set `UseShellExecute = false`, pass arguments via `ProcessStartInfo.ArgumentList`, and prefix untrusted paths safely to prevent flag injection (`-i` followed by `./` or resolved full path).
3. **Path Sanitization**: Canonicalize paths with `Path.GetFullPath` when resolving archive entries, cover art caches, or subtitle downloads, verifying the target stays inside the intended cache directory.
4. **Zero Silent Telemetry**: Frog Player operates 100% offline by default. Online metadata/subtitle lookups and stream casting require explicit user action or opt-in settings. Never log user file paths or media titles to external services.
