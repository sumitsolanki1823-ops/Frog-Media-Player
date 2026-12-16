---
name: windows-api
description: >-
  Use this skill when implementing Windows 11 OS integrations such as DWM Mica/Acrylic
  backdrops, SMTC (System Media Transport Controls), Taskbar ThumbButtons/Progress,
  SetThreadExecutionState sleep prevention, or Jump Lists in FrogPlayer.App/Infrastructure.
---

# Windows API Integration

## Core OS Integrations

1. **DWM Backdrop (`dwmapi.dll`)**:
   - `DwmSetWindowAttribute` (`DWMWA_USE_IMMERSIVE_DARK_MODE = 20`, `DWMWA_SYSTEMBACKDROP_TYPE = 38` -> `DWMSBT_MAINWINDOW` Mica / `DWMSBT_TRANSIENTWINDOW` Acrylic).
   - Guard with `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)` and fail gracefully on Windows 10.
2. **Sleep Prevention (`kernel32.dll`)**:
   - Call `SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED)` ONLY while video playback is actively `Playing` and window is unminimized; clear to `ES_CONTINUOUS` immediately on `Paused`, `Stopped`, or disposal.
3. **System Media Transport Controls (SMTC) & Taskbar**:
   - Wire `TaskbarItemInfo` progress state (`Normal` playing, `Paused` yellow, `Error` red) and thumbnail play/pause/next buttons.
   - Sync play/pause/next/previous hardware media keys cleanly to `IMediaPlaybackEngine`.
4. **Single-Instance & File Associations**:
   - Use named mutex + named pipe (`FrogPlayer.SingleInstance`) to forward double-clicked files from Explorer into the active window queue.
