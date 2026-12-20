# Frog Player Privacy Policy

**Last Updated:** December 19, 2026  
**Publisher:** FrogPlayer Studio  
**Product:** Frog Player (Windows Desktop x64)

Frog Player is a local-first Windows desktop media player. Your media files, playback activity, and preferences stay on your device.

## 1. Data We Do Not Collect
Frog Player does **not** collect, transmit, sell, or share personal data, advertising identifiers, usage analytics, or silent background telemetry. Frog Player contains no third-party ad SDKs or behavioral trackers.

## 2. Information Stored Locally on Your Device
To provide normal player functionality, Frog Player stores configuration and library files exclusively on your Windows device under `%LOCALAPPDATA%\FrogPlayer\`:
- **Application Settings (`settings.json`):** UI theme, decoder profile, audio/subtitle preferences, equalizer settings, and recent media history.
- **Media Library Database (`library.db`):** Local SQLite index of folders you choose to scan, media metadata tags, playlists, and resume playback positions.
- **Cached Thumbnails & Timeline Previews:** Temporary frame previews extracted locally using FFmpeg.
- **Diagnostic Crash Logs (`logs/` / `CrashLogs/`):** Technical error details (exception type, stack trace, OS version, timestamp) written locally only if an unexpected error occurs. Crash reports are never uploaded automatically; you control whether to share them.

## 3. User-Initiated Network Activity
Frog Player operates completely offline for local media playback. Network connections occur **only** when you explicitly initiate an online action:
- **Opening Network Streams / URLs:** When you paste or open an `http://`, `https://`, or `rtsp://` stream URL, or resolve a supported video URL via the optional `yt-dlp` integration, the request connects directly to the host you specified (`FrogPlayer/0.1 LibVLC/3.0.24` user-agent). Those external servers are governed by their own privacy policies.
- **Local Network Discovery / Casting (Optional):** When you trigger DLNA/UPnP/Chromecast renderer discovery, Frog Player communicates only over your local area network (LAN).
- **Digital Signature Timestamps (Installers):** Standard Windows Authenticode verification may contact public timestamp/certificate authorities managed by Windows.

## 4. Permissions & Hardware Access
- **File System:** Accessed only for files, folders, subtitles, playlists, or save destinations you open, drag-and-drop, or add to your Library.
- **Microphone / Webcam / Screen Capture:** Accessed only if you explicitly start a recording or capture session.

## 5. Your Control & Data Deletion
You can clear recent watch history or remove library folders at any time inside Frog Player, delete `%LOCALAPPDATA%\FrogPlayer\`, or remove all local user data when prompted by the Frog Player Uninstaller.

## 6. Children's Privacy
Frog Player does not knowingly collect personal information from children or any other users.

## 7. Changes & Contact
Updates to this policy are published in the official repository:  
- **Issues & Support:** https://github.com/sumitsolanki1823-ops/Frog-Media-Player/issues
