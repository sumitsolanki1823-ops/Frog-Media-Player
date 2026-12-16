---
name: security-audit
description: >-
  Use this skill when auditing FFmpeg CLI wrappers, playlist URL validation,
  subtitle/metadata sanitization, or cache file path resolution for security flaws.
---

# Security Audit for Frog Player

## Threat Model Checklist

1. **FFmpeg / FFprobe Command Injection**:
   - Confirm `UseShellExecute = false` and `ProcessStartInfo.ArgumentList` everywhere.
   - Reject paths containing null bytes (`\0`); canonicalize via `Path.GetFullPath`.
2. **Playlist & Stream SSRF / Scheme Abuse**:
   - Allowlist `http`, `https`, `rtsp`, `rtsps`, and validated local files only.
   - Block `javascript:`, `data:`, `file://` UNC leaks (`\\attacker\share`) from untrusted remote `.m3u` playlists unless explicitly permitted by the user.
3. **Path Traversal in Cache & Subtitles**:
   - Verify `Path.GetFullPath(target).StartsWith(Path.GetFullPath(cacheRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)`.
4. **Metadata & Subtitle Sanitization**:
   - Strip script tags and control characters (`\u0000`–`\u001F` except `\t`, `\r`, `\n`) before rendering in UI.
