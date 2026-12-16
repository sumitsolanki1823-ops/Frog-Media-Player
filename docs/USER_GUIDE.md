# Frog Player — Installation, Build, Test & User Guide

## 1. System Requirements
- Windows 10 (1903+) or Windows 11 (`win-x64` / 64-bit)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (required only when building from source; portable ZIP and installer are self-contained)
- Optional external CLI tools (auto-detected from `tools\`, `PATH`, or WinGet):
  - `ffmpeg.exe` & `ffprobe.exe` (for format conversion, adaptive HD muxing, capture, and seekbar thumbnails)
  - `yt-dlp.exe` (bundled in `tools\yt-dlp.exe` for supported online video links & multi-resolution stream extraction)

## 2. Installation & Uninstallation (Windows x64)
### Installing from `setup-frogplayer-win64.exe`
1. Download or locate `FrogPlayer\artifacts\installer\setup-frogplayer-win64.exe`.
2. Run `setup-frogplayer-win64.exe` and complete the setup wizard (`InstallDir` defaults to `C:\Program Files\FrogPlayer`).
3. Keep **"Launch Frog Player"** checked on Finish to start Frog Player cleanly under standard user privileges (preserving drag-and-drop support).

### Portable Bundle
1. Extract `FrogPlayer\artifacts\portable\FrogPlayer-0.1.0-win64-portable.zip` to any writable folder.
2. Run `FrogPlayer.App.exe` directly (no installation required).
   - Use `--new-instance` (or `--no-one-instance`) to open additional player windows simultaneously.

### Complete Uninstallation
1. Open **Windows Settings -> Apps -> Installed apps**, search for **Frog Player**, and click **Uninstall** (or run `uninstall.exe` inside the installation folder).
2. The NSIS uninstaller removes application binaries, shortcuts, and registry keys (`HKLM\Software\FrogPlayer` and ARP uninstall registration).

## 3. Build & Automated Testing (From Source)
```powershell
# Restore & build full solution
dotnet build FrogPlayer\FrogPlayer.sln -c Release

# Run all 5 automated test suites (Unit, Media, Integration, Performance, UIAutomation)
dotnet test FrogPlayer\FrogPlayer.sln -c Release

# Publish self-contained win-x64 portable package
dotnet publish FrogPlayer\src\FrogPlayer.App\FrogPlayer.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o FrogPlayer\artifacts\portable\FrogPlayer-win-x64

# Compile Windows Installer (requires NSIS makensis.exe)
& "C:\Program Files (x86)\NSIS\makensis.exe" /V3 "/DPUBLISH_DIR=c:\Users\solan\OneDrive\Desktop\clone\FrogPlayer\artifacts\portable\FrogPlayer-win-x64" "/DOUT_FILE=c:\Users\solan\OneDrive\Desktop\clone\FrogPlayer\artifacts\installer\setup-frogplayer-win64.exe" "c:\Users\solan\OneDrive\Desktop\clone\FrogPlayer\build\frogplayer-installer.nsi"
```

## 4. User Guide
- **Home Dashboard**: Paste any file path, YouTube URL, or stream link in the Quick URL box, resume recent media, or open local files/folders.
- **Universal Video Player**: Supports local media (`.mp4`, `.mkv`, `.avi`, `.mov`, `.webm`, `.flv`, audio, `.m3u`/`.m3u8`/`.pls`/`.xspf`), network protocols (`http/https`, `rtsp`, `udp://@:1234`, `rtp`, `rtmp`, `mms`, `srt`), subtitles (`.srt`, `.vtt`, `.ass`, `.ssa`, `.sub`), A-B looping, speed control, fullscreen floating controls (`F` / `Esc`), and right-click context menus.
- **Video Quality Selection**: For supported online videos, use the **Quality** selector on the transport bar or **Video -> Stream Quality** to switch between `Auto` (adapts to measured connection throughput) and source-available resolutions (`144p` through `2160p 4K` / `Original`) while preserving playback position.
- **Video Downloader & Queue**: Switch to **Video Downloader** in the navigation strip, paste a URL, click **Analyze URL** to inspect available video+audio or audio-only formats and sizes, choose destination folder & parallel segments (`1–8` HTTP range connections), and monitor live MB/s speed, ETA, Pause/Resume checkpoints, Retry, Cancel, and post-download file verification.
- **History & Preferences**: Access **History** from the navigation strip (`View -> Watch History`) and configure themes, hardware decoding, caching buffers, preferred quality, and download settings via **Tools -> Preferences (`Ctrl+P`)**.
