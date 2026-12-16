---
name: wpf-fluent-design
description: >-
  Use this skill when building or styling WPF windows, custom controls, transport
  bars, Fluent Design Mica/Acrylic surfaces, or theme ResourceDictionaries in
  FrogPlayer.App and FrogPlayer.UI.
---

# WPF & Windows 11 Fluent Design for Frog Player

## Design System

- **Themes**: `assets/themes/FrogDark.xaml`, `FrogLight.xaml`, `FrogEmerald.xaml`.
- **Brush Tokens**: Always reference `{DynamicResource FrogAccentBrush}`, `{DynamicResource SurfaceBaseBrush}`, `{DynamicResource SurfaceElevatedBrush}`, `{DynamicResource TextPrimaryBrush}`.
- **Typography**: `Segoe UI Variable` for UI, `JetBrains Mono` for timecodes (`00:42:18 / 01:58:10`), `Segoe Fluent Icons` for glyphs.

## Airspace & Video Overlay Pattern

LibVLCSharp `VideoView` uses a native Win32 `HWND` (`HwndHost`). Standard WPF elements inside the same `Window` cannot render translucently *on top* of an `HWND`.
- **Solution**: Host playback overlays (floating transport bar, dual subtitles, OSD volume/seek toast) in a synchronized child overlay `Window` (`AllowsTransparency="True"`, `WindowStyle="None"`, `Owner = mainWindow`) or use D3DImage compositing.

## Checklist

- [ ] No hardcoded colors in XAML views
- [ ] Zero business logic in `.xaml.cs`
- [ ] `AutomationProperties.Name` set on every icon-only transport button
- [ ] DPI scaling (`PerMonitorV2`) verified in `app.manifest`
