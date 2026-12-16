using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.Streaming;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class StreamingViewModel : ObservableObject, IDisposable
{
    private readonly IMediaPlaybackEngine _engine;
    private readonly IUiDispatcher? _dispatcher;
    private readonly IMediaEventBus? _eventBus;
    private readonly PlaylistViewModel? _playlist;
    private readonly IStreamUrlResolver _streamResolver;
    private readonly IDisposable _stateSub;
    private readonly IDisposable _errorSub;
    private readonly IDisposable _bufferSub;

    [ObservableProperty]
    private string _streamUrl = string.Empty;

    [ObservableProperty]
    private StreamBufferProfile _bufferProfile = StreamBufferProfile.Balanced;

    [ObservableProperty]
    private bool _useRtspOverTcp;

    [ObservableProperty]
    private string _validationMessage = "Enter a stream URL (HTTP/HTTPS/HLS, RTSP, UDP, RTP, RTMP, MMS, SRT).";

    [ObservableProperty]
    private bool _isLastOpenSucceeded;

    [ObservableProperty]
    private ServiceDiscoveryCategoryInfo? _selectedServiceDiscovery;

    [ObservableProperty]
    private string _serviceDiscoveryStatus = "Select a LAN / Podcast discovery module and click Scan.";

    [ObservableProperty]
    private string _preferredQualityKey = "Auto";

    [ObservableProperty]
    private bool _autoQualityBySpeed = true;

    [ObservableProperty]
    private StreamQualityOption? _selectedQuality;

    [ObservableProperty]
    private string _currentQualityBadge = "Auto";

    [ObservableProperty]
    private bool _hasQualityOptions;

    [ObservableProperty]
    private bool _hasStreamError;

    [ObservableProperty]
    private string _activeSourceTitle = string.Empty;

    private string _lastRawSourceUrl = string.Empty;
    private TimeSpan _activeStreamDuration = TimeSpan.Zero;

    public ObservableCollection<StreamQualityOption> AvailableQualities { get; } = [];
    public ObservableCollection<ServiceDiscoveryCategoryInfo> ServiceDiscoveryCategories { get; } = [];
    public ObservableCollection<DiscoveredServiceMedia> DiscoveredServices { get; } = [];
    public IReadOnlyList<StreamBufferProfile> BufferProfiles { get; } = Enum.GetValues<StreamBufferProfile>();

    public StreamingViewModel(
        IMediaPlaybackEngine engine,
        IUiDispatcher? dispatcher = null,
        IMediaEventBus? eventBus = null,
        PlaylistViewModel? playlist = null,
        IStreamUrlResolver? streamResolver = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        _dispatcher = dispatcher;
        _eventBus = eventBus;
        _playlist = playlist;
        _streamResolver = streamResolver ?? new YtDlpStreamResolver();
        if (eventBus is not null)
        {
            _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnPlaybackStateChanged);
            _errorSub = eventBus.Subscribe<PlaybackErrorEvent>(OnPlaybackError);
            _bufferSub = eventBus.Subscribe<PlaybackBufferingEvent>(OnPlaybackBuffering);
        }
        else
        {
            _stateSub = EmptyDisposable.Instance;
            _errorSub = EmptyDisposable.Instance;
            _bufferSub = EmptyDisposable.Instance;
        }

        RefreshServiceCategories();
    }

    [RelayCommand]
    private async Task OpenStreamAsync(CancellationToken cancellationToken)
    {
        await OpenStreamInternalAsync(autoPlay: true, cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private Task EnqueueStreamAsync(CancellationToken cancellationToken) =>
        OpenStreamInternalAsync(autoPlay: false, cancellationToken);

    [RelayCommand]
    private async Task RetryCurrentStreamAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(StreamUrl) && !string.IsNullOrWhiteSpace(_lastRawSourceUrl))
        {
            StreamUrl = _lastRawSourceUrl;
        }

        await OpenStreamInternalAsync(autoPlay: true, cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private async Task SwitchQualityAsync(StreamQualityOption? option, CancellationToken cancellationToken)
    {
        if (option is null)
        {
            return;
        }

        var effective = option.IsAutoOption
            ? YtDlpStreamResolver.SelectQualityOption(AvailableQualities, "Auto", AutoQualityBySpeed ? NetworkSpeedTracker.CurrentMbps : 20.0)
            : option;

        var badgeText = option.IsAutoOption ? $"Auto ({effective.Label})" : effective.Label;
        var resumePos = _engine.Position;
        var title = string.IsNullOrWhiteSpace(ActiveSourceTitle) ? (_engine.CurrentMedia?.DisplayName ?? StreamUrl) : ActiveSourceTitle;

        RunOnUi(() =>
        {
            PreferredQualityKey = option.Key;
            SelectedQuality = option;
            CurrentQualityBadge = badgeText;
            HasStreamError = false;
            ValidationMessage = $"Switching quality to {badgeText}...";
        });

        if (_playlist is not null)
        {
            await _playlist.ReplaceCurrentStreamAsync(
                effective.VideoUrl,
                title,
                _activeStreamDuration,
                effective.AudioUrl,
                badgeText,
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var item = new MediaItem(
                Guid.NewGuid(),
                effective.VideoUrl,
                title,
                MediaType.Stream,
                _activeStreamDuration,
                AudioSlaveUri: effective.AudioUrl,
                QualityLabel: badgeText);
            await _engine.OpenAsync(item, cancellationToken).ConfigureAwait(false);
        }

        if (resumePos > TimeSpan.FromSeconds(1))
        {
            // Wait briefly for LibVLC demuxer before restoring exact timestamp without restarting from 00:00.
            await Task.Delay(350, cancellationToken).ConfigureAwait(false);
            await _engine.SeekAsync(resumePos, cancellationToken).ConfigureAwait(false);
        }

        RunOnUi(() => ValidationMessage = $"Playing {badgeText}: {title}");
    }

    private async Task OpenStreamInternalAsync(bool autoPlay, CancellationToken cancellationToken)
    {
        var validated = StreamUrlValidator.ValidateRemoteStreamMrl(StreamUrl);
        if (validated.IsFailure)
        {
            SetValidation(validated.Error.Message);
            RunOnUi(() => HasStreamError = true);
            IsLastOpenSucceeded = false;
            return;
        }

        var (uri, mrl) = validated.Value;
        _engine.NetworkCachingMs = (int)BufferProfile;
        _engine.UseRtspOverTcp = UseRtspOverTcp;
        _lastRawSourceUrl = mrl;
        StreamUrl = mrl;

        string targetMrl;
        string? audioSlaveMrl = null;
        string label;
        TimeSpan duration = TimeSpan.Zero;
        string qualityBadge = PreferredQualityKey;
        IReadOnlyList<StreamQualityOption>? qualityOptions = null;

        if (_streamResolver.IsExtractorCandidate(uri))
        {
            RunOnUi(() => HasStreamError = false);
            SetValidation($"Resolving streams & qualities from {uri.Host}...");
            var speedMbps = AutoQualityBySpeed ? NetworkSpeedTracker.CurrentMbps : 100.0;
            var resolved = await _streamResolver.AnalyzeStreamAsync(uri, mrl, PreferredQualityKey, speedMbps, cancellationToken).ConfigureAwait(false);
            if (resolved.IsFailure)
            {
                IsLastOpenSucceeded = false;
                RunOnUi(() => HasStreamError = true);
                SetValidation(resolved.Error.Message);
                _eventBus?.Publish(new PlaybackErrorEvent(resolved.Error.Message));
                return;
            }

            targetMrl = resolved.Value.StreamMrl;
            audioSlaveMrl = resolved.Value.AudioSlaveMrl;
            label = resolved.Value.DisplayTitle;
            duration = resolved.Value.Duration;
            qualityBadge = resolved.Value.SelectedQualityLabel;
            qualityOptions = resolved.Value.QualityOptions;
        }
        else
        {
            targetMrl = mrl;
            var host = string.IsNullOrWhiteSpace(uri.Host) ? mrl : uri.Host;
            label = $"{host}{uri.AbsolutePath.TrimEnd('/')}";
            if (string.IsNullOrWhiteSpace(label) || label.Length > 72)
            {
                label = host;
            }

            qualityBadge = "Original";
        }

        _activeStreamDuration = duration;
        RunOnUi(() =>
        {
            ActiveSourceTitle = label;
            CurrentQualityBadge = qualityBadge;
            AvailableQualities.Clear();
            if (qualityOptions is { Count: > 0 })
            {
                foreach (var opt in qualityOptions)
                {
                    AvailableQualities.Add(opt);
                }

                SelectedQuality = AvailableQualities.FirstOrDefault(o =>
                    string.Equals(o.Key, PreferredQualityKey, StringComparison.OrdinalIgnoreCase))
                    ?? AvailableQualities[0];
                HasQualityOptions = AvailableQualities.Count > 1;
            }
            else
            {
                SelectedQuality = null;
                HasQualityOptions = false;
            }
        });

        if (_playlist is not null && !autoPlay)
        {
            var queued = new MediaItem(Guid.NewGuid(), targetMrl, label, MediaType.Stream, duration, AudioSlaveUri: audioSlaveMrl, QualityLabel: qualityBadge);
            _playlist.EnqueueExternalItem(queued);
            IsLastOpenSucceeded = true;
            RunOnUi(() => HasStreamError = false);
            SetValidation($"Enqueued {uri.Scheme.ToUpperInvariant()} stream to playlist.");
            return;
        }

        IsLastOpenSucceeded = true;
        RunOnUi(() => HasStreamError = false);
        SetValidation($"Connecting {label} [{qualityBadge}] ({(int)BufferProfile} ms buffer)...");

        if (_playlist is not null)
        {
            await _playlist.OpenLocationAsync(targetMrl, label, isStream: true, duration, audioSlaveMrl, qualityBadge, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var item = new MediaItem(Guid.NewGuid(), targetMrl, label, MediaType.Stream, duration, AudioSlaveUri: audioSlaveMrl, QualityLabel: qualityBadge);
            await _engine.OpenAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    partial void OnUseRtspOverTcpChanged(bool value) => _engine.UseRtspOverTcp = value;

    private void OnPlaybackStateChanged(PlaybackStateChangedEvent evt)
    {
        if (evt.Item?.MediaType != MediaType.Stream)
        {
            return;
        }

        if (evt.Current == PlaybackState.Playing)
        {
            SetValidation($"Playing stream: {evt.Item.DisplayName}");
        }
    }

    private void OnPlaybackBuffering(PlaybackBufferingEvent evt)
    {
        if (_engine.CurrentMedia?.MediaType == MediaType.Stream && evt.CachePercent < 99.5f)
        {
            SetValidation($"Buffering stream ({evt.CachePercent:0}%)...");
        }
    }

    private void OnPlaybackError(PlaybackErrorEvent evt)
    {
        if (_engine.CurrentMedia?.MediaType == MediaType.Stream)
        {
            RunOnUi(() => HasStreamError = true);
            SetValidation(evt.Message);
        }
    }

    private void RunOnUi(Action action)
    {
        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

    private void SetValidation(string text) => RunOnUi(() => ValidationMessage = text);

    [RelayCommand]
    private void RefreshServiceCategories()
    {
        var list = _engine.GetAvailableServiceDiscoveries();
        void Apply()
        {
            ServiceDiscoveryCategories.Clear();
            foreach (var item in list)
            {
                ServiceDiscoveryCategories.Add(item);
            }

            SelectedServiceDiscovery ??= ServiceDiscoveryCategories.FirstOrDefault(static c =>
                string.Equals(c.Name, "upnp", StringComparison.OrdinalIgnoreCase))
                ?? ServiceDiscoveryCategories.FirstOrDefault();
        }

        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(Apply);
        }
        else
        {
            Apply();
        }
    }

    [RelayCommand]
    private async Task ScanServicesAsync(CancellationToken cancellationToken)
    {
        var selected = SelectedServiceDiscovery;
        if (selected is null)
        {
            RefreshServiceCategories();
            selected = SelectedServiceDiscovery;
        }

        if (selected is null)
        {
            ServiceDiscoveryStatus = "No VLC service discovery modules reported.";
            return;
        }

        void SetStatus(string msg)
        {
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(() => ServiceDiscoveryStatus = msg);
            }
            else
            {
                ServiceDiscoveryStatus = msg;
            }
        }

        SetStatus($"Scanning {selected.LongName} ({selected.Name})...");
        var found = await _engine.DiscoverServicesAsync(selected.Name, cancellationToken).ConfigureAwait(false);

        void Populate()
        {
            DiscoveredServices.Clear();
            foreach (var item in found)
            {
                DiscoveredServices.Add(item);
            }

            ServiceDiscoveryStatus = found.Count > 0
                ? $"Found {found.Count} item(s) via {selected.LongName}."
                : $"No active streams/devices advertised via {selected.Name}.";
        }

        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(Populate);
        }
        else
        {
            Populate();
        }
    }

    [RelayCommand]
    private Task OpenDiscoveredServiceAsync(DiscoveredServiceMedia? serviceMedia, CancellationToken cancellationToken)
    {
        if (serviceMedia is null || string.IsNullOrWhiteSpace(serviceMedia.Uri))
        {
            return Task.CompletedTask;
        }

        var item = new MediaItem(Guid.NewGuid(), serviceMedia.Uri, serviceMedia.Title, MediaType.Stream, TimeSpan.Zero);
        if (_playlist is not null)
        {
            return _playlist.OpenLocationAsync(serviceMedia.Uri, serviceMedia.Title, isStream: true, cancellationToken: cancellationToken);
        }

        return _engine.OpenAsync(item, cancellationToken);
    }

    public void Dispose()
    {
        _stateSub.Dispose();
        _errorSub.Dispose();
        _bufferSub.Dispose();
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
