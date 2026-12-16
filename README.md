# Frog Player

A modular, high-performance **Windows 11 Fluent Design** media player built on **.NET 8**, **WPF**, **Clean Architecture**, **LibVLCSharp**, and **FFmpeg**.

## Project Structure

- `src/` — 15 isolated assemblies (`Domain`, `Core`, `Infrastructure`, `MediaEngine`, `AudioEngine`, `VideoEngine`, `Subtitles`, `Streaming`, `Library`, `Playlists`, `Metadata`, `Conversion`, `UI`, `Settings`, `App`)
- `tests/` — 5 test suites (`UnitTests`, `IntegrationTests`, `MediaTests`, `PerformanceTests`, `UIAutomationTests`)
- `assets/` — Branding logos, SVG icons, animation tokens, XAML theme dictionaries (`FrogDark`, `FrogLight`, `FrogEmerald`), and typography specs
- `docs/` — [Blueprint](docs/BLUEPRINT.md), [Architecture](docs/ARCHITECTURE.md), [Compatibility Matrix](docs/COMPATIBILITY.md), [Roadmap](docs/ROADMAP.md), [Features](docs/FEATURES.md), [Third-Party Licenses](docs/THIRD-PARTY-LICENSES.md)
- `build/` — CI workflow and Windows packaging scripts
- `.agents/` — Dedicated Antigravity customization library (`rules/`, `skills/`, `agents/`, `mcp_config.json`)

## Build & Test

```powershell
dotnet build FrogPlayer.sln
dotnet test FrogPlayer.sln
```
