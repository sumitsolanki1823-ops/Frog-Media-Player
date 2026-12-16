---
name: animation-design
description: >-
  Use this skill when designing XAML storyboards, Lottie frog mascot animations,
  floating transport bar auto-hide transitions, or GPU-composited micro-interactions
  in FrogPlayer.UI and assets/animations.
---

# Animation Design for Frog Player

## Motion Principles

- **Budget**: `8.33 ms` per frame (120 Hz capable). Animate ONLY GPU-composited properties (`Opacity`, `RenderTransform` `TranslateTransform`/`ScaleTransform`).
- **Tokens** (`assets/animations/animation-tokens.json`):
  - Micro hover/press: `120 ms`
  - Control/tooltip state: `220 ms`
  - Fullscreen HUD auto-hide fade: `280 ms`
  - Side drawer (Playlist / EQ) slide: `320 ms` (`CubicEase` Decelerate)
- **Reduced Motion**: Always check `SystemParameters.ClientAreaAnimation`; snap state immediately (`0 ms`) when disabled.
- **Frog Brand Micro-Interactions**: Subtle spring bounce on play toggle and splash/loading frog hop animation.
