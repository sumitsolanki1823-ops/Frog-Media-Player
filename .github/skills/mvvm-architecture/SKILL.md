---
name: mvvm-architecture
description: >-
  Use this skill when implementing ViewModels, observable state, RelayCommands,
  or event-bus synchronization between FrogPlayer engines and FrogPlayer.UI.
---

# MVVM Architecture in Frog Player

## Rules

1. ViewModels inherit from `ObservableObject` (`CommunityToolkit.Mvvm.ComponentModel`) and live in `FrogPlayer.UI` or `FrogPlayer.App`.
2. ViewModels MUST depend only on domain/engine abstractions (`IMediaPlaybackEngine`, `IAudioPipeline`, `IPlaylistService`, `ISettingsStore`)—never on `Window`, `Dispatcher`, or `LibVLCSharp`.
3. Marshal engine events onto the UI thread via an injected `IUiDispatcher` abstraction so ViewModels remain 100% unit-testable without a WPF message loop.

## Standard Pattern

```csharp
public sealed partial class TransportViewModel : ObservableObject
{
    private readonly IMediaPlaybackEngine _engine;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayPauseCommand))]
    private PlaybackState _state = PlaybackState.Stopped;

    [RelayCommand(CanExecute = nameof(CanTogglePlayPause))]
    private Task PlayPauseAsync(CancellationToken ct) =>
        State == PlaybackState.Playing ? _engine.PauseAsync(ct) : _engine.PlayAsync(ct);

    private bool CanTogglePlayPause() => State is not PlaybackState.Error;
}
```

## Verification

- Test every ViewModel command, `CanExecute` transition, and property notification in `tests/UIAutomationTests/`.
