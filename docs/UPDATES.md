# Frog Player Update System (VLC-Style)

Frog Player uses a VLC-inspired over-the-air update system modeled directly after `vlc/src/misc/update.c`, `include/vlc_update.h`, and `UpdatePane.qml`.

## How It Works

1. **Architecture-specific status file (HTTPS, <= 64 KiB):**
   - Base URL: `https://raw.githubusercontent.com/sumitsolanki1823-ops/Frog-Media-Player/main/build/updates/status`
   - Automatically resolves to `-win-x64` or `-win-arm64` (matching VLC's `UPDATE_VLC_STATUS_URL "-win-x64"` pattern).
   - Format:
     ```text
     0.1.3
     https://github.com/.../setup-frogplayer-win64.exe
     SHA256: <64-hex-digest>
     Release description text (any "security" notice is highlighted in red).
     ```
2. **Inline UpdatePane Banner (`Help -> Check for Updates...`):**
   - Appears cleanly beneath the menu bar with **Details**, **Re-check**, **Download / Cancel / Install & Close**, and **Dismiss** buttons.
   - Runs background checks asynchronously 3 seconds after launch when `EnableUpdateNotifications` is enabled and `UpdateCheckIntervalDays` (default: `7` days) has elapsed.
   - Silently stays hidden on startup if up-to-date or offline; displays full status when triggered explicitly via **Help -> Check for Updates...** or **About -> Check for Updates**.
3. **Integrity & Safety:**
   - Enforces HTTPS for both the status file and installer download URL.
   - Optional companion `status-win-x64.sha256` sidecar verification.
   - Mandatory post-download SHA-256 verification (and optional RSA-SHA256 detached signature when a trusted public key is configured).
   - Deletes partial, cancelled, corrupted, or unverified files immediately (mirroring VLC's `vlc_unlink` behavior).
   - Never forces a restart during playback — asks the user to click **Install & Close**.
   - Automatically detects Microsoft Store / MSIX builds and defers updates to the Store.

## Publishing a Release

Generate `build/updates/status-win-x64` and `status-win-x64.sha256` with one command:

```powershell
.\build\generate-update-status.ps1 `
    -Version "0.1.4" `
    -DownloadUrl "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/download/v0.1.4/setup-frogplayer-win64.exe" `
    -InstallerPath ".\artifacts\installer\setup-frogplayer-win64.exe" `
    -Description "Release notes here (mention security if applicable)."
```

Commit and push `build/updates/status-win-x64` and `build/updates/status-win-x64.sha256` after uploading the release binary.
