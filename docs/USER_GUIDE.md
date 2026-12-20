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

### Upgrading an existing installation
1. Close Frog Player before starting setup.
2. Run the new `setup-frogplayer-win64.exe` as an administrator.
3. Setup selects the registered install folder and replaces the application files in place. Do not select a different folder unless you want a separate installation.

The upgrade does not run the old uninstaller, so it does not remove files outside the selected install folder.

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

# Build and sign the release package (requires Windows SDK signing tools, NSIS,
# a trusted code-signing certificate, and the environment variables documented
# in docs/WINDOWS-CODE-SIGNING.md)
.\build\build-release.ps1 -Configuration Release -Runtime win-x64
```

See [Windows Code Signing](WINDOWS-CODE-SIGNING.md) for certificate setup,
release signing, verification, renewal, and SmartScreen limitations.

## 4. User Guide
- **Open Media & Network Streams**: Open local files, folders, discs, capture devices, or YouTube and online stream URLs (`http/https`, `rtsp`, `udp://@:1234`, `rtp`, `rtmp`, `mms`, `srt`) via **Media -> Open File... (`Ctrl+O`)** or **Open Network Stream... (`Ctrl+N`)**.
- **Video Quality Selection**: For supported online videos, use the **Quality** selector on the transport bar or **Video -> Stream Quality** to switch between `Auto` (adapts to measured connection throughput) and source-available resolutions (`144p` through `2160p 4K` / `Original`) while preserving playback position.
- **Preferences & Settings**: Configure themes, hardware decoding, caching buffers, preferred quality, and shortcuts via **Tools -> Preferences (`Ctrl+P`)**.
