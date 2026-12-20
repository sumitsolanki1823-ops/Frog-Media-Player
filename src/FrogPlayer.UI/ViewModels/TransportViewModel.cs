using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class TransportViewModel : ObservableObject, IDisposable
{
    private readonly IMediaPlaybackEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDisposable _stateSub;
    private readonly IDisposable _positionSub;
    private readonly IDisposable _errorSub;
    private readonly IDisposable _bufferSub;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayPauseCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private PlaybackState _playbackState = PlaybackState.Stopped;

    [ObservableProperty]
    private string _title = "Frog Player — Drop media or click Open";

    [ObservableProperty]
    private string _formattedPosition = "00:00";

    [ObservableProperty]
    private string _formattedDuration = "00:00";

    [ObservableProperty]
    private string _formattedDurationDisplay = "00:00";

    [ObservableProperty]
    private bool _showRemainingTime;

    [ObservableProperty]
    private double _positionSeconds;

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private bool _isUserScrubbing;

    [ObservableProperty]
    private double _volume = 0.85;

    [ObservableProperty]
    private bool _isMuted;

    [ObservableProperty]
    private double _playbackSpeed = 1.0;

    [ObservableProperty]
    private bool _isFullscreen;

    [ObservableProperty]
    private string? _statusBanner;

    [ObservableProperty]
    private bool _isStatusError;

    public IReadOnlyList<double> AvailableSpeeds { get; } = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0];

    public TransportViewModel(IMediaPlaybackEngine engine, IMediaEventBus eventBus, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _engine = engine;
        _dispatcher = dispatcher;
        _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnPlaybackStateChanged);
        _positionSub = eventBus.Subscribe<PlaybackPositionChangedEvent>(OnPlaybackPositionChanged);
        _errorSub = eventBus.Subscribe<PlaybackErrorEvent>(OnPlaybackError);
        _bufferSub = eventBus.Subscribe<PlaybackBufferingEvent>(OnPlaybackBuffering);
    }

    [RelayCommand(CanExecute = nameof(CanTogglePlayPause))]
    private Task PlayPauseAsync(CancellationToken cancellationToken) =>
        PlaybackState == PlaybackState.Playing
            ? _engine.PauseAsync(cancellationToken)
            : _engine.PlayAsync(cancellationToken);

    private bool CanTogglePlayPause() => _engine.CurrentMedia is not null && PlaybackState != PlaybackState.Error;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync(CancellationToken cancellationToken) => _engine.StopAsync(cancellationToken);

    private bool CanStop() => PlaybackState != PlaybackState.Stopped;

    [RelayCommand]
    private Task SeekDeltaAsync(double deltaSeconds, CancellationToken cancellationToken)
    {
        var target = _engine.Position + TimeSpan.FromSeconds(deltaSeconds);
        return _engine.SeekAsync(target, cancellationToken);
    }

    [RelayCommand]
    private async Task CommitSeekAsync(CancellationToken cancellationToken)
    {
        var target = TimeSpan.FromSeconds(Math.Max(0, PositionSeconds));
        await _engine.SeekAsync(target, cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() => IsUserScrubbing = false);
    }

    [RelayCommand]
    private Task SeekToAsync(TimeSpan position, CancellationToken cancellationToken) =>
        _engine.SeekAsync(position, cancellationToken);

    [RelayCommand]
    private void ToggleRemainingTime()
    {
        ShowRemainingTime = !ShowRemainingTime;
        UpdateTimeProperties(_engine.Position, _engine.Duration);
    }

    [RelayCommand]
    private void ToggleMute() => IsMuted = !IsMuted;

    [RelayCommand]
    private void AdjustVolume(double delta) => Volume = Math.Clamp(Volume + delta, AudioLevels.MinVolume, AudioLevels.MaxVolume);

    [RelayCommand]
    private void SetSpeed(double speed) => PlaybackSpeed = Math.Clamp(speed, 0.25, 4.0);

    [RelayCommand]
    private void AdjustSpeed(double delta) => PlaybackSpeed = Math.Clamp(Math.Round((PlaybackSpeed + delta) * 100.0) / 100.0, 0.25, 4.0);

    [RelayCommand]
    private void ToggleFullscreen() => IsFullscreen = !IsFullscreen;

    [RelayCommand]
    private void DismissStatus()
    {
        StatusBanner = null;
        IsStatusError = false;
    }

    partial void OnVolumeChanged(double value) => _engine.SetVolume(value);
    partial void OnIsMutedChanged(bool value) => _engine.SetMuted(value);
    partial void OnPlaybackSpeedChanged(double value) => _engine.SetPlaybackSpeed(value);

    private void OnPlaybackStateChanged(PlaybackStateChangedEvent evt)
    {
        _dispatcher.Invoke(() =>
        {
            PlaybackState = evt.Current;
            Title = evt.Item?.DisplayName ?? "Frog Player — Drop media or click Open";
            if (evt.Current is PlaybackState.Playing or PlaybackState.Stopped)
            {
                StatusBanner = null;
                IsStatusError = false;
            }
            else if (evt.Current != PlaybackState.Error && !IsStatusError)
            {
                StatusBanner = null;
            }

            UpdateTimeProperties(_engine.Position, _engine.Duration);
        });
    }

    private void OnPlaybackPositionChanged(PlaybackPositionChangedEvent evt)
    {
        _dispatcher.Invoke(() => UpdateTimeProperties(evt.Position, evt.Duration));
    }

    private void OnPlaybackError(PlaybackErrorEvent evt)
    {
        _dispatcher.Invoke(() =>
        {
            IsStatusError = true;
            StatusBanner = evt.Message;
        });
    }

    private void OnPlaybackBuffering(PlaybackBufferingEvent evt)
    {
        _dispatcher.Invoke(() =>
        {
            if (evt.CachePercent < 99.5f)
            {
                IsStatusError = false;
                StatusBanner = $"Buffering {evt.CachePercent:0}%...";
            }
            else if (!IsStatusError && StatusBanner is not null && StatusBanner.StartsWith("Buffering ", StringComparison.Ordinal))
            {
                StatusBanner = null;
            }
        });
    }

    private void UpdateTimeProperties(TimeSpan position, TimeSpan duration)
    {
        FormattedPosition = TimecodeFormatter.Format(position);
        FormattedDuration = TimecodeFormatter.Format(duration);
        var remaining = duration > position ? duration - position : TimeSpan.Zero;
        FormattedDurationDisplay = ShowRemainingTime && duration > TimeSpan.Zero
            ? $"-{TimecodeFormatter.Format(remaining)}"
            : FormattedDuration;
        DurationSeconds = Math.Max(0, duration.TotalSeconds);
        if (!IsUserScrubbing)
        {
            PositionSeconds = Math.Max(0, position.TotalSeconds);
        }
    }

    public void Dispose()
    {
        _stateSub.Dispose();
        _positionSub.Dispose();
        _errorSub.Dispose();
        _bufferSub.Dispose();
    }
}
