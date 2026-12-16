# Frog Player Typography & Font Stack

| Role | Primary Font | Fallback Stack | License |
|---|---|---|---|
| UI Display & Body | `Segoe UI Variable` | `Inter`, `Segoe UI`, `Arial` | Windows System / SIL OFL (Inter) |
| Timecodes & Telemetry | `JetBrains Mono` | `Cascadia Mono`, `Consolas` | SIL OFL 1.1 |
| Transport & Action Glyphs | `Segoe Fluent Icons` | `Segoe MDL2 Assets`, SVG fallback | Windows System |
| Subtitle Default | `Noto Sans` | `Segoe UI`, `Microsoft YaHei UI` | SIL OFL 1.1 |

Place bundled `.ttf` / `.otf` files (e.g., `JetBrainsMono-Regular.ttf`, `Inter-Variable.ttf`) in this directory and register them in `FrogPlayer.UI` with `pack://application:,,,/FrogPlayer.UI;component/Assets/Fonts/#<Family>` if shipping custom fonts.
