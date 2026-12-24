using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Library;
using FrogPlayer.MediaEngine;
using FrogPlayer.Streaming;

namespace FrogPlayer.UI.ViewModels;

public enum SleepTimerAction
{
    Pause,
    Stop,
    Exit,
}

public sealed record WatchHistoryEntryView(
    string SourceUri,
    string DisplayName,
    string SourceTypeLabel,
    string LastPlayedLabel);

public sealed partial class MainPlayerViewModel : ObservableObject, IDisposable
{
    private readonly IMediaPlaybackEngine? _engine;
    private readonly IMediaLibraryStore? _libraryStore;
    private readonly IUiDispatcher? _dispatcher;
    private readonly IDisposable _stateSub;
    private readonly IDisposable _positionSub;

    private Guid? _pendingResumeMediaId;
    private MediaItem? _lastActiveMedia;
    private TimeSpan _lastActivePosition = TimeSpan.Zero;
    private TimeSpan _lastActiveDuration = TimeSpan.Zero;
    private CancellationTokenSource? _osdCts;
    private CancellationTokenSource? _sleepTimerCts;
    private DateTime _sleepTimerEndUtc;
    private bool _pausedByMinimize;
    private int _disposed;

    public TransportViewModel Transport { get; }
    public PlaylistViewModel Playlist { get; }
    public SubtitleOverlayViewModel Subtitles { get; }
    public LibraryViewModel Library { get; }
    public EqualizerViewModel Equalizer { get; }
    public VideoControlsViewModel VideoControls { get; }
    public ConversionViewModel Conversion { get; }
    public StreamingViewModel Streaming { get; }
    public SettingsViewModel Settings { get; }
    public UpdateViewModel Update { get; }

    public ObservableCollection<string> RecentMedia { get; } = [];
    public ObservableCollection<WatchHistoryEntryView> HistoryEntries { get; } = [];
    public event EventHandler? CloseRequested;

    [ObservableProperty]
    private int _activeWorkspaceTab;

    [ObservableProperty]
    private int _effectsTabIndex;

    [ObservableProperty]
    private bool _isMinimalInterface;

    [ObservableProperty]
    private bool _showAdvancedControls;

    [ObservableProperty]
    private bool _showStatusBar = true;

    [ObservableProperty]
    private string _osdMessage = string.Empty;

    [ObservableProperty]
    private bool _isFullscreenControlsVisible;

    [ObservableProperty]
    private bool _isMiniMode;

    [ObservableProperty]
    private SleepTimerAction _sleepTimerAction = SleepTimerAction.Pause;

    [ObservableProperty]
    private bool _isSleepTimerActive;

    [ObservableProperty]
    private bool _isSleepOnTrackEnd;

    [ObservableProperty]
    private string _sleepTimerLabel = string.Empty;

    public MainPlayerViewModel(
        TransportViewModel transport,
        PlaylistViewModel playlist,
        SubtitleOverlayViewModel subtitles,
        LibraryViewModel library,
        EqualizerViewModel equalizer,
        VideoControlsViewModel videoControls,
        ConversionViewModel conversion,
        StreamingViewModel streaming,
        SettingsViewModel settings,
        IMediaPlaybackEngine? engine = null,
        IMediaEventBus? eventBus = null,
        IMediaLibraryStore? libraryStore = null,
        IUiDispatcher? dispatcher = null,
        UpdateViewModel? update = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentNullException.ThrowIfNull(subtitles);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(equalizer);
        ArgumentNullException.ThrowIfNull(videoControls);
        ArgumentNullException.ThrowIfNull(conversion);
        ArgumentNullException.ThrowIfNull(streaming);
        ArgumentNullException.ThrowIfNull(settings);

        Transport = transport;
        Playlist = playlist;
        Subtitles = subtitles;
        Library = library;
        Equalizer = equalizer;
        VideoControls = videoControls;
        Conversion = conversion;
        Streaming = streaming;
        Settings = settings;
        Update = update ?? new UpdateViewModel(settings, updateEngine: null, dispatcher: dispatcher);
        Update.CloseRequested += OnUpdateCloseRequested;
        _libraryStore = libraryStore;
        _dispatcher = dispatcher;
        _engine = engine;

        Settings.PropertyChanged += OnSettingsPropertyChanged;
        Subtitles.PropertyChanged += OnSubtitlesPropertyChanged;
        Transport.PropertyChanged += OnTransportPropertyChanged;
        VideoControls.PropertyChanged += OnVideoControlsPropertyChanged;
        Playlist.PropertyChanged += OnPlaylistPropertyChanged;
        Streaming.PropertyChanged += OnStreamingPropertyChanged;
        Playlist.PlaylistCompleted += OnPlaylistCompleted;

        SyncEngineOptionsFromSettings();
        Streaming.UseRtspOverTcp = Settings.UseRtspOverTcp;

        if (eventBus is not null && engine is not null)
        {
            _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnPlaybackStateChanged);
            _positionSub = eventBus.Subscribe<PlaybackPositionChangedEvent>(OnPlaybackPositionChanged);
        }
        else
        {
            _stateSub = EmptyDisposable.Instance;
            _positionSub = EmptyDisposable.Instance;
        }
    }

    public void SyncAfterSettingsLoaded()
    {
        SyncEngineOptionsFromSettings();
        VideoControls.IsNormalizeEnabled = Settings.EnableDynamicRangeNormalizer;
        if (Enum.TryParse<FrogPlayer.VideoEngine.DeinterlaceAlgorithm>(Settings.DefaultDeinterlace, true, out var deinterlace))
        {
            VideoControls.SelectedDeinterlaceMode = deinterlace;
        }
        Streaming.UseRtspOverTcp = Settings.UseRtspOverTcp;
        Streaming.PreferredQualityKey = Settings.PreferredQuality;
        Streaming.AutoQualityBySpeed = Settings.AutoQualityBySpeed;

        Subtitles.SubtitleFontSize = Settings.SubtitleFontSize;
        RecentMedia.Clear();
        HistoryEntries.Clear();
        foreach (var path in Settings.RecentMediaPaths.Where(static p => !string.IsNullOrWhiteSpace(p)).Take(10))
        {
            RecentMedia.Add(path);
            HistoryEntries.Add(BuildHistoryView(path));
        }
    }

    [RelayCommand]
    private async Task OpenHistoryItemAsync(WatchHistoryEntryView? entry, CancellationToken cancellationToken)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.SourceUri))
        {
            return;
        }

        if (!await OpenFromClipboardTextAsync(entry.SourceUri, cancellationToken).ConfigureAwait(false) &&
            File.Exists(entry.SourceUri))
        {
            await Playlist.AddPathsAsync([entry.SourceUri], autoPlayFirst: true, cancellationToken).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private async Task ClearHistoryAsync(CancellationToken cancellationToken)
    {
        RecentMedia.Clear();
        HistoryEntries.Clear();
        await Settings.UpdateRecentMediaAsync(Array.Empty<string>(), cancellationToken).ConfigureAwait(false);
    }

    private static WatchHistoryEntryView BuildHistoryView(string sourceUri)
    {
        var isStream = sourceUri.Contains("://", StringComparison.Ordinal);
        var name = isStream ? sourceUri : Path.GetFileName(sourceUri);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = sourceUri;
        }

        return new WatchHistoryEntryView(
            sourceUri,
            name,
            isStream ? "Online / Stream" : "Local File",
            "Recent");
    }

    [RelayCommand]
    private void ToggleMinimalInterface() => IsMinimalInterface = !IsMinimalInterface;

    [RelayCommand]
    private void ToggleMiniMode() => IsMiniMode = !IsMiniMode;

    [RelayCommand]
    private void ToggleAdvancedControls() => ShowAdvancedControls = !ShowAdvancedControls;

    [RelayCommand]
    private void ToggleStatusBar() => ShowStatusBar = !ShowStatusBar;

    public void SetSleepTimerAction(SleepTimerAction action)
    {
        SleepTimerAction = action;
        ShowOsd($"Sleep Timer Action: {action}");
    }

    public void StartSleepTimer(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            CancelSleepTimer();
            return;
        }

        CancelSleepTimerCore(notify: false);
        _sleepTimerEndUtc = DateTime.UtcNow.Add(duration);
        var cts = new CancellationTokenSource();
        _sleepTimerCts = cts;

        SetUiProperty(() =>
        {
            IsSleepOnTrackEnd = false;
            IsSleepTimerActive = true;
            SleepTimerLabel = FormatSleepLabel(duration);
        });
        ShowOsd($"Sleep Timer: {duration.TotalMinutes:0} min ({SleepTimerAction})");

        _ = RunSleepTimerCountdownAsync(cts.Token);
    }

    public void StartSleepAfterCurrentTrack()
    {
        CancelSleepTimerCore(notify: false);
        SetUiProperty(() =>
        {
            IsSleepOnTrackEnd = true;
            IsSleepTimerActive = true;
            SleepTimerLabel = "Sleep: End of Track";
        });
        ShowOsd($"Sleep Timer: After current track ({SleepTimerAction})");
    }

    [RelayCommand]
    public void CancelSleepTimer() => CancelSleepTimerCore(notify: true);

    private void CancelSleepTimerCore(bool notify)
    {
        _sleepTimerCts?.Cancel();
        _sleepTimerCts?.Dispose();
        _sleepTimerCts = null;
        SetUiProperty(() =>
        {
            IsSleepOnTrackEnd = false;
            IsSleepTimerActive = false;
            SleepTimerLabel = string.Empty;
        });
        if (notify)
        {
            ShowOsd("Sleep Timer cancelled");
        }
    }

    private async Task RunSleepTimerCountdownAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var remaining = _sleepTimerEndUtc - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    await ExecuteSleepActionAsync().ConfigureAwait(false);
                    return;
                }

                var label = FormatSleepLabel(remaining);
                SetUiProperty(() => SleepTimerLabel = label);
                var delay = remaining > TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : remaining;
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly by user or shutdown.
        }
    }

    private async Task ExecuteSleepActionAsync()
    {
        var action = SleepTimerAction;
        CancelSleepTimerCore(notify: false);

        switch (action)
        {
            case SleepTimerAction.Pause:
                if (_engine is not null)
                {
                    await _engine.PauseAsync().ConfigureAwait(false);
                }

                ShowOsd("Sleep Timer: Playback paused");
                break;
            case SleepTimerAction.Stop:
                if (_engine is not null)
                {
                    await _engine.StopAsync().ConfigureAwait(false);
                }

                ShowOsd("Sleep Timer: Playback stopped");
                break;
            case SleepTimerAction.Exit:
                SetUiProperty(() => CloseRequested?.Invoke(this, EventArgs.Empty));
                break;
        }
    }

    private static string FormatSleepLabel(TimeSpan remaining)
    {
        var clamped = remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        return clamped.TotalHours >= 1
            ? $"Sleep {clamped:h\\:mm\\:ss}"
            : $"Sleep {clamped:mm\\:ss}";
    }

    private void SetUiProperty(Action update)
    {
        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(update);
        }
        else
        {
            update();
        }
    }

    public async Task HandleWindowMinimizedStateAsync(bool isMinimized)
    {
        if (_engine is null)
        {
            return;
        }

        if (isMinimized)
        {
            if (Settings.PauseOnMinimize && Transport.PlaybackState == PlaybackState.Playing)
            {
                _pausedByMinimize = true;
                await _engine.PauseAsync().ConfigureAwait(false);
            }
        }
        else if (_pausedByMinimize)
        {
            _pausedByMinimize = false;
            if (Transport.PlaybackState == PlaybackState.Paused)
            {
                await _engine.PlayAsync().ConfigureAwait(false);
            }
        }
    }

    [RelayCommand]
    private void ClearRecentMedia()
    {
        RecentMedia.Clear();
        _ = Settings.UpdateRecentMediaAsync(Array.Empty<string>());
    }

    [RelayCommand]
    private async Task RecordActiveOrDesktopAsync(CancellationToken cancellationToken)
    {
        if (Conversion.IsRecording)
        {
            await Conversion.StopRecordingCommand.ExecuteAsync(null).ConfigureAwait(false);
            return;
        }

        var current = _engine?.CurrentMedia;
        if (current is not null &&
            current.MediaType == MediaType.Stream &&
            StreamUrlValidator.ValidateRemoteStreamMrl(current.SourceUri).IsSuccess)
        {
            Conversion.RecordStreamUrl = current.SourceUri;
            await Conversion.StartStreamRecordingCommand.ExecuteAsync(null).ConfigureAwait(false);
        }
        else
        {
            await Conversion.StartDesktopRecordingCommand.ExecuteAsync(null).ConfigureAwait(false);
        }
    }

    public async Task<bool> OpenFromClipboardTextAsync(string? rawText, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return false;
        }

        var candidate = rawText.Trim().Trim('"');
        if (File.Exists(candidate))
        {
            await HandleDroppedPathsAsync([candidate], cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (Directory.Exists(candidate))
        {
            await Playlist.OpenFolderAsync(candidate, cancellationToken).ConfigureAwait(false);
            return true;
        }

        var validated = StreamUrlValidator.ValidateRemoteStreamMrl(candidate);
        if (validated.IsSuccess)
        {
            Streaming.StreamUrl = validated.Value.LibVlcMrl;
            await Streaming.OpenStreamCommand.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    public Task OpenDiscLocationAsync(string discUri, string label, CancellationToken cancellationToken = default)
    {
        return Playlist.OpenLocationAsync(discUri, label, isStream: true, cancellationToken: cancellationToken);
    }

    public async Task HandleDroppedPathsAsync(IEnumerable<string> paths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var all = paths.Where(static p => !string.IsNullOrWhiteSpace(p)).ToArray();

        var subtitleFiles = all.Where(SubtitleOverlayViewModel.IsSupportedSubtitleFile).ToArray();
        var streamUrls = all.Where(static p =>
            !File.Exists(p) &&
            !Directory.Exists(p) &&
            !SubtitleOverlayViewModel.IsSupportedSubtitleFile(p) &&
            StreamUrlValidator.ValidateRemoteStreamMrl(p).IsSuccess).ToArray();
        var mediaAndPlaylistFiles = all.Where(p =>
            !SubtitleOverlayViewModel.IsSupportedSubtitleFile(p) &&
            !streamUrls.Contains(p, StringComparer.Ordinal)).ToArray();

        if (mediaAndPlaylistFiles.Length > 0)
        {
            await Playlist.AddPathsAsync(mediaAndPlaylistFiles, autoPlayFirst: true, cancellationToken).ConfigureAwait(false);
        }

        foreach (var streamUrl in streamUrls)
        {
            await OpenFromClipboardTextAsync(streamUrl, cancellationToken).ConfigureAwait(false);
        }

        if (subtitleFiles.Length > 0)
        {
            var result = await Subtitles.LoadSubtitleFileAsync(subtitleFiles[0], cancellationToken).ConfigureAwait(false);
            if (result.Warning is not null)
            {
                ShowOsd(result.Warning);
            }
        }
    }

    private void OnPlaybackPositionChanged(PlaybackPositionChangedEvent evt)
    {
        if (evt.Position > TimeSpan.Zero)
        {
            _lastActivePosition = evt.Position;
        }

        if (evt.Duration > TimeSpan.Zero)
        {
            _lastActiveDuration = evt.Duration;
        }
    }

    private void OnPlaybackStateChanged(PlaybackStateChangedEvent evt)
    {
        if (evt.Current == PlaybackState.Opening && evt.Item is not null)
        {
            PersistResumeSnapshotIfNeeded();
            var recentTarget = evt.Item.SourceUri.Contains("googlevideo.com/", StringComparison.OrdinalIgnoreCase) &&
                               !string.IsNullOrWhiteSpace(Streaming.StreamUrl)
                ? Streaming.StreamUrl
                : evt.Item.SourceUri;
            RecordRecentMedia(recentTarget);
            _lastActiveMedia = evt.Item;
            _lastActivePosition = TimeSpan.Zero;
            _lastActiveDuration = evt.Item.Duration;
            _pendingResumeMediaId = evt.Item.Id;
            return;
        }

        if (evt.Current == PlaybackState.Playing && evt.Item is not null)
        {
            _lastActiveMedia = evt.Item;
            if (_pendingResumeMediaId == evt.Item.Id)
            {
                _pendingResumeMediaId = null;
                _ = TryRestoreResumePositionAsync(evt.Item);
            }

            return;
        }

        if (evt.Current == PlaybackState.Completed && evt.Item is not null)
        {
            _pendingResumeMediaId = null;
            _lastActivePosition = TimeSpan.Zero;
            _ = SaveWatchProgressSafeAsync(evt.Item.SourceUri, TimeSpan.Zero);
            if (IsSleepTimerActive && IsSleepOnTrackEnd)
            {
                _ = ExecuteSleepActionAsync();
            }

            return;
        }

        if (evt.Current == PlaybackState.Stopped)
        {
            PersistResumeSnapshotIfNeeded();
        }
    }

    private void PersistResumeSnapshotIfNeeded()
    {
        if (!Settings.ResumePlayback || _libraryStore is null || _lastActiveMedia is null)
        {
            return;
        }

        if (PlaybackCoordinator.ShouldSaveResumePosition(_lastActivePosition, _lastActiveDuration))
        {
            _ = SaveWatchProgressSafeAsync(_lastActiveMedia.SourceUri, _lastActivePosition);
        }
    }

    private async Task TryRestoreResumePositionAsync(MediaItem item)
    {
        if (!Settings.ResumePlayback || _libraryStore is null || _engine is null || item.MediaType == MediaType.Stream)
        {
            return;
        }

        try
        {
            var saved = await _libraryStore.GetWatchProgressAsync(item.SourceUri).ConfigureAwait(false);
            if (saved > TimeSpan.FromSeconds(10) &&
                (_engine.Duration <= TimeSpan.Zero || saved < TimeSpan.FromTicks((long)(_engine.Duration.Ticks * 0.95))))
            {
                await _engine.SeekAsync(saved).ConfigureAwait(false);
                ShowOsd($"Resumed at {TimecodeFormatter.Format(saved)}");
            }
        }
        catch
        {
            // Resume lookup failure should never interrupt playback.
        }
    }

    private async Task SaveWatchProgressSafeAsync(string sourceUri, TimeSpan position)
    {
        if (_libraryStore is null)
        {
            return;
        }

        try
        {
            await _libraryStore.SaveWatchProgressAsync(sourceUri, position, DateTime.UtcNow).ConfigureAwait(false);
        }
        catch
        {
            // Resume persistence is best-effort background work.
        }
    }

    private void RecordRecentMedia(string sourceUri)
    {
        if (string.IsNullOrWhiteSpace(sourceUri))
        {
            return;
        }

        void Update()
        {
            var existingIdx = -1;
            for (int i = 0; i < RecentMedia.Count; i++)
            {
                if (string.Equals(RecentMedia[i], sourceUri, StringComparison.OrdinalIgnoreCase))
                {
                    existingIdx = i;
                    break;
                }
            }

            if (existingIdx == 0)
            {
                return;
            }

            if (existingIdx > 0)
            {
                RecentMedia.RemoveAt(existingIdx);
            }

            RecentMedia.Insert(0, sourceUri);
            while (RecentMedia.Count > 10)
            {
                RecentMedia.RemoveAt(RecentMedia.Count - 1);
            }

            HistoryEntries.Clear();
            foreach (var p in RecentMedia)
            {
                HistoryEntries.Add(BuildHistoryView(p));
            }

            _ = Settings.UpdateRecentMediaAsync(RecentMedia.ToArray());
        }

        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(Update);
        }
        else
        {
            Update();
        }
    }

    private void SyncEngineOptionsFromSettings()
    {
        if (_engine is null)
        {
            return;
        }

        _engine.UseHardwareDecoding = Settings.EnableHardwareDecoding;
        _engine.HardwareDecoderProfile = Settings.HardwareDecoderProfile;
        _engine.AudioOutputEngine = Settings.AudioOutputEngine;
        _engine.CinemaAudioMode = Settings.CinemaAudioMode;
        _engine.FileCachingMs = Settings.FileCachingMs;
        _engine.NetworkCachingMs = Settings.NetworkCachingMs;
        _engine.UseRtspOverTcp = Settings.UseRtspOverTcp;
    }

    private void OnSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsViewModel.EnableHardwareDecoding)
            or nameof(SettingsViewModel.HardwareDecoderProfile)
            or nameof(SettingsViewModel.AudioOutputEngine)
            or nameof(SettingsViewModel.CinemaAudioMode)
            or nameof(SettingsViewModel.FileCachingMs)
            or nameof(SettingsViewModel.NetworkCachingMs))
        {
            SyncEngineOptionsFromSettings();
            if (e.PropertyName == nameof(SettingsViewModel.CinemaAudioMode) && _engine is not null)
            {
                ShowOsd($"Cinema Audio: {Settings.CinemaAudioMode}");
                if (_engine.CurrentMedia is not null)
                {
                    _ = _engine.ReloadWithUpdatedFiltersAsync();
                }
            }
        }
        else if (e.PropertyName == nameof(SettingsViewModel.EnableDynamicRangeNormalizer))
        {
            VideoControls.IsNormalizeEnabled = Settings.EnableDynamicRangeNormalizer;
        }
        else if (e.PropertyName == nameof(SettingsViewModel.DefaultDeinterlace) &&
                 Enum.TryParse<FrogPlayer.VideoEngine.DeinterlaceAlgorithm>(Settings.DefaultDeinterlace, true, out var deinterlace))
        {
            VideoControls.SelectedDeinterlaceMode = deinterlace;
        }
        else if (e.PropertyName == nameof(SettingsViewModel.UseRtspOverTcp))
        {
            SyncEngineOptionsFromSettings();
            Streaming.UseRtspOverTcp = Settings.UseRtspOverTcp;
        }
        else if (e.PropertyName == nameof(SettingsViewModel.SubtitleFontSize))
        {
            if (Math.Abs(Subtitles.SubtitleFontSize - Settings.SubtitleFontSize) > 0.1)
            {
                Subtitles.SubtitleFontSize = Settings.SubtitleFontSize;
            }
        }
        else if (e.PropertyName == nameof(SettingsViewModel.PreferredQuality))
        {
            Streaming.PreferredQualityKey = Settings.PreferredQuality;
        }
        else if (e.PropertyName == nameof(SettingsViewModel.AutoQualityBySpeed))
        {
            Streaming.AutoQualityBySpeed = Settings.AutoQualityBySpeed;
        }
    }

    private void OnSubtitlesPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubtitleOverlayViewModel.SubtitleFontSize))
        {
            if (Math.Abs(Settings.SubtitleFontSize - Subtitles.SubtitleFontSize) > 0.1)
            {
                Settings.SubtitleFontSize = Subtitles.SubtitleFontSize;
            }
        }
        else if (e.PropertyName == nameof(SubtitleOverlayViewModel.IsSubtitleEnabled))
        {
            ShowOsd($"Subtitles: {(Subtitles.IsSubtitleEnabled ? "On" : "Off")}");
        }
    }

    private void OnPlaylistCompleted(object? sender, EventArgs e)
    {
        if (Settings.QuitAtEndOfPlaylist)
        {
            Action trigger = () => CloseRequested?.Invoke(this, EventArgs.Empty);
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(trigger);
            }
            else
            {
                trigger();
            }
        }
    }

    public void ShowOsd(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        _osdCts?.Cancel();
        _osdCts?.Dispose();
        var cts = new CancellationTokenSource();
        _osdCts = cts;

        void SetText(string text)
        {
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(() => OsdMessage = text);
            }
            else
            {
                OsdMessage = text;
            }
        }

        SetText(message);
        _ = Task.Delay(1700, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
            {
                SetText(string.Empty);
            }
        }, TaskScheduler.Default);
    }

    private void OnTransportPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TransportViewModel.Volume):
                ShowOsd($"Volume: {(int)Math.Round(Transport.Volume * 100)}%");
                break;
            case nameof(TransportViewModel.IsMuted):
                ShowOsd(Transport.IsMuted ? "Muted" : $"Volume: {(int)Math.Round(Transport.Volume * 100)}%");
                break;
            case nameof(TransportViewModel.PlaybackSpeed):
                ShowOsd($"Speed: {Transport.PlaybackSpeed:0.##}x");
                break;
            case nameof(TransportViewModel.PlaybackState):
                if (Transport.PlaybackState is PlaybackState.Paused or PlaybackState.Stopped)
                {
                    ShowOsd(Transport.PlaybackState.ToString());
                }

                break;
        }
    }

    private void OnVideoControlsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(VideoControlsViewModel.SelectedAspectRatio):
                ShowOsd($"Aspect Ratio: {VideoControls.SelectedAspectRatio}");
                break;
            case nameof(VideoControlsViewModel.SelectedCropMode):
                ShowOsd($"Crop: {VideoControls.SelectedCropMode}");
                break;
            case nameof(VideoControlsViewModel.SelectedScaleMode):
                ShowOsd($"Zoom: {VideoControls.SelectedScaleMode}");
                break;
            case nameof(VideoControlsViewModel.SelectedDeinterlaceMode):
                ShowOsd($"Deinterlace: {VideoControls.SelectedDeinterlaceMode}");
                break;
            case nameof(VideoControlsViewModel.SelectedAudioTrack) when VideoControls.SelectedAudioTrack is not null:
                ShowOsd($"Audio Track: {VideoControls.SelectedAudioTrack.Label}");
                break;
            case nameof(VideoControlsViewModel.SelectedSubtitleTrack) when VideoControls.SelectedSubtitleTrack is not null:
                ShowOsd($"Subtitle Track: {VideoControls.SelectedSubtitleTrack.Label}");
                break;
            case nameof(VideoControlsViewModel.SelectedAudioDevice) when VideoControls.SelectedAudioDevice is not null:
                ShowOsd($"Audio Device: {VideoControls.SelectedAudioDevice.Name}");
                break;
            case nameof(VideoControlsViewModel.SelectedVideoTransform):
                ShowOsd($"Transform: {VideoControls.SelectedVideoTransform}");
                break;
            case nameof(VideoControlsViewModel.SelectedVisualization):
                ShowOsd($"Visualization: {VideoControls.SelectedVisualization}");
                break;
            case nameof(VideoControlsViewModel.AudioDelay):
                ShowOsd($"Audio Delay: {VideoControls.FormattedAudioDelay}");
                break;
            case nameof(VideoControlsViewModel.SnapshotStatus) when !string.IsNullOrWhiteSpace(VideoControls.SnapshotStatus):
                ShowOsd(VideoControls.SnapshotStatus);
                break;
            case nameof(VideoControlsViewModel.BookmarkStatus) when !string.IsNullOrWhiteSpace(VideoControls.BookmarkStatus):
                ShowOsd(VideoControls.BookmarkStatus);
                break;
        }
    }

    private void OnPlaylistPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlaylistViewModel.RepeatMode))
        {
            ShowOsd($"Repeat: {Playlist.RepeatMode}");
        }
        else if (e.PropertyName == nameof(PlaylistViewModel.IsShuffleEnabled))
        {
            ShowOsd($"Shuffle: {(Playlist.IsShuffleEnabled ? "On" : "Off")}");
        }
    }

    private void OnStreamingPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StreamingViewModel.UseRtspOverTcp) &&
            Settings.UseRtspOverTcp != Streaming.UseRtspOverTcp)
        {
            Settings.UseRtspOverTcp = Streaming.UseRtspOverTcp;
        }
        else if (e.PropertyName == nameof(StreamingViewModel.PreferredQualityKey) &&
                 !string.Equals(Settings.PreferredQuality, Streaming.PreferredQualityKey, StringComparison.OrdinalIgnoreCase))
        {
            Settings.PreferredQuality = Streaming.PreferredQualityKey;
        }
    }

    private void OnUpdateCloseRequested(object? sender, EventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _osdCts?.Cancel();
        _osdCts?.Dispose();
        _osdCts = null;
        _sleepTimerCts?.Cancel();
        _sleepTimerCts?.Dispose();
        _sleepTimerCts = null;
        Settings.PropertyChanged -= OnSettingsPropertyChanged;
        Subtitles.PropertyChanged -= OnSubtitlesPropertyChanged;
        Transport.PropertyChanged -= OnTransportPropertyChanged;
        VideoControls.PropertyChanged -= OnVideoControlsPropertyChanged;
        Playlist.PropertyChanged -= OnPlaylistPropertyChanged;
        Streaming.PropertyChanged -= OnStreamingPropertyChanged;
        Playlist.PlaylistCompleted -= OnPlaylistCompleted;
        Update.CloseRequested -= OnUpdateCloseRequested;
        PersistResumeSnapshotIfNeeded();
        _stateSub.Dispose();
        _positionSub.Dispose();
        Transport.Dispose();
        Playlist.Dispose();
        Subtitles.Dispose();
        VideoControls.Dispose();
        Conversion.Dispose();
        Streaming.Dispose();
        Update.Dispose();
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
