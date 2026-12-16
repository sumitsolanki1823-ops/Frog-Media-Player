---
description: Windows 11 Fluent Design, WPF styling, animation budgets, and Frog Player visual identity rules.
---

# Frog Player UI Design Rules

## Visual Identity & Fluent Design

- Follow **Windows 11 Fluent Design**: Mica/Acrylic backdrop with safe dark fallback (`#0B0F12`), crisp 1px subtle borders, rounded corners (`8px` cards, `4px` controls, `999px` pills), and clear typographic hierarchy (`Segoe UI Variable` + `JetBrains Mono` for timecodes).
- Brand Accent: `FrogEmerald` (`#10B981` primary, `#34D399` hover, `#047857` pressed). Never hardcode hex values inside `.xaml` views—reference `DynamicResource` / `StaticResource` theme keys from `assets/themes/`.
- Support `FrogDark`, `FrogLight`, and `FrogEmerald` themes with WCAG AA minimum 4.5:1 text contrast.

## WPF & MVVM Hygiene

- **Zero Business Logic in Code-Behind**: `.xaml.cs` files may only contain `InitializeComponent()`, visual-tree / Win32 interop (`HwndHost`, DWM Mica backdrop, fullscreen cursor auto-hide), and animation triggers.
- Use `CommunityToolkit.Mvvm` source generators (`[ObservableProperty]`, `[RelayCommand]`) for ViewModels.
- All user-visible strings must be resource-ready (no hardcoded untranslatable UI literals in ViewModels).
- Respect Windows `SystemParameters.ClientAreaAnimation` / reduced-motion accessibility settings; disable non-essential transitions when reduced motion is enabled.
- Maintain smooth 60–120 FPS transport bar & timeline scrubbing: avoid layout passes (`Width`/`Margin` animations) on every frame; animate `RenderTransform` / `Opacity` instead.
