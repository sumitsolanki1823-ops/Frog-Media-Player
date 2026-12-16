---
name: accessibility-and-shortcuts
description: >-
  Use this skill when implementing Windows high-contrast themes, screen-reader
  automation properties, DirectWrite subtitle styling, or customizable keyboard
  shortcuts in FrogPlayer.UI and FrogPlayer.Settings.
---

# Accessibility & Keyboard Shortcuts

## Accessibility Checklist

- **Screen Readers**: Set `AutomationProperties.Name` and `AutomationProperties.HelpText` on every transport button, slider, equalizer band, and playlist row.
- **High Contrast & DPI**: Support `SystemParameters.HighContrast` theme fallback and `PerMonitorV2` DPI scaling without clipped text or overlapping controls.
- **Subtitle Readability**: Provide font family, size (`14–48 pt`), text/outline/background-box opacity, and real-time `+50ms / -50ms` delay controls.

## Default Shortcut Map

| Action | Default Key |
|---|---|
| Play / Pause | `Space` |
| Seek `-5s` / `+5s` | `Left` / `Right` |
| Volume `+5%` / `-5%` | `Up` / `Down` |
| Mute Toggle | `M` |
| Fullscreen Toggle | `F` / `Esc` |
| Subtitle Delay `-50ms` / `+50ms` | `G` / `H` |
| A-B Loop Set / Clear | `[` / `]` / `\` |

Store user overrides in `AppSettings` and detect keybinding conflicts before saving.
