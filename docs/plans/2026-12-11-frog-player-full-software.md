# Frog Player Full Software Implementation Plan

> **Governance:** Built using `writing-plans`, `clean-code`, `architect-review`, and Frog Player workspace skills (`csharp-dotnet`, `wpf-fluent-design`, `mvvm-architecture`, `libvlcsharp-integration`, `ffmpeg-integration`, `audio-processing`, `windows-api`, `security-audit`, `unit-testing`).

**Goal:** Evolve the Frog Player MVP into a complete, production-structured Windows 11 VLC-style desktop media player across all 15 assemblies (`src/`) and 5 test suites (`tests/`).

**Architecture:** Clean Architecture DAG with `FrogPlayer.App` as the WPF composition root, `FrogPlayer.UI` holding pure `CommunityToolkit.Mvvm` ViewModels and Fluent themes, and isolated domain/engine assemblies (`MediaEngine`, `AudioEngine`, `VideoEngine`, `Subtitles`, `Streaming`, `Library`, `Playlists`, `Metadata`, `Conversion`, `Settings`, `Infrastructure`) communicating via `IMediaEventBus`.

**Tech Stack:** .NET 8, WPF (`net8.0-windows`), `LibVLCSharp` 3.10.2, `VideoLAN.LibVLC.Windows` 3.0.24, `CommunityToolkit.Mvvm` 8.3.2, `Microsoft.Data.Sqlite` 8.x, FFmpeg/FFprobe CLI (`ProcessStartInfo.ArgumentList`), xUnit.

---

### Task 1: SQLite Media Library, Metadata & Playlist Formats (Milestone A)
**Files:**
- Modify: `Directory.Packages.props`, `src/FrogPlayer.Library/FrogPlayer.Library.csproj`
- Create: `src/FrogPlayer.Library/SqliteMediaLibraryStore.cs`
- Create: `src/FrogPlayer.Metadata/FfprobeMetadataExtractor.cs`
- Create: `src/FrogPlayer.Playlists/PlsAndXspfSerializers.cs`
- Create: `src/FrogPlayer.UI/ViewModels/LibraryViewModel.cs`
- Test: `tests/IntegrationTests/LibrarySqliteAndPlaylistTests.cs`

**Verification:** `dotnet test FrogPlayer.sln --filter "FullyQualifiedName~IntegrationTests"`

---

### Task 2: Audio EQ, Track Switching, Video Controls & Dynamic Settings (Milestone B)
**Files:**
- Modify: `src/FrogPlayer.MediaEngine/PlaybackCoordinator.cs`, `src/FrogPlayer.MediaEngine/LibVlcPlaybackEngine.cs` (add audio/subtitle track enumeration, LibVLC native 10-band `Equalizer`, aspect ratio, snapshot capture)
- Create: `src/FrogPlayer.UI/ViewModels/EqualizerViewModel.cs`
- Create: `src/FrogPlayer.UI/ViewModels/VideoControlsViewModel.cs`
- Create: `src/FrogPlayer.UI/ViewModels/SettingsViewModel.cs`
- Test: `tests/UnitTests/EqualizerAndTrackTests.cs`

**Verification:** `dotnet test FrogPlayer.sln --filter "FullyQualifiedName~UnitTests"`

---

### Task 3: Streaming, FFmpeg Conversion Studio & Recording (Milestone C)
**Files:**
- Create: `src/FrogPlayer.Conversion/FfmpegMediaConverter.cs`
- Create: `src/FrogPlayer.Conversion/DesktopCaptureCommandBuilder.cs`
- Create: `src/FrogPlayer.UI/ViewModels/ConversionViewModel.cs`
- Create: `src/FrogPlayer.UI/ViewModels/StreamingViewModel.cs`
- Test: `tests/MediaTests/ConversionAndCaptureTests.cs`

**Verification:** `dotnet test FrogPlayer.sln --filter "FullyQualifiedName~MediaTests"`

---

### Task 4: Windows 11 OS Integrations, Crash Diagnostics & Full Multi-View Fluent Shell (Milestone D)
**Files:**
- Create: `src/FrogPlayer.Infrastructure/Diagnostics/CrashDiagnosticsService.cs`
- Create: `src/FrogPlayer.App/Interop/WindowsSystemInterop.cs` (DWM Mica/Dark titlebar, `SetThreadExecutionState` sleep prevention, single-instance named pipe)
- Modify: `src/FrogPlayer.App/DependencyInjection/ServiceCollectionExtensions.cs`
- Modify: `src/FrogPlayer.App/App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs` (Full multi-tab Fluent studio: Now Playing, Library, Audio/Video EQ, Convert & Stream, Settings)
- Modify: `docs/COMPATIBILITY.md`, `docs/ROADMAP.md`
- Test: `tests/UIAutomationTests/FullStudioViewModelTests.cs`

**Verification:** `dotnet build FrogPlayer.sln` (`0` warnings/errors) & `dotnet test FrogPlayer.sln` (all 5 suites green).
