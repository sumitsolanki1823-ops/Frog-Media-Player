---
name: auto-update
description: >-
  Use this skill when designing signed Windows app auto-updates, GitHub Releases
  manifest verification, SHA-256 integrity checks, or Velopack/MSIX update flows
  in FrogPlayer.App and build/.
---

# Signed Auto-Update & Release Verification

## Security & Reliability Rules

1. **Transport & Verification**: Fetch release metadata strictly over `HTTPS` (e.g., GitHub Releases API) and verify both Authenticode signature and `SHA256SUMS.txt` digest before staging an update.
2. **Packaging Compatibility**: Match the updater technology to the distribution format (`MSIX` App Installer vs `Velopack` for portable/self-installing `.exe`).
3. **User Control**: Check asynchronously off the startup critical path; allow disabling automatic checks and never force-restart during active media playback or conversion jobs.
