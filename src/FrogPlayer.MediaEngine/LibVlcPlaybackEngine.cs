using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Threading.Channels;
using FrogPlayer.AudioEngine;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.VideoEngine;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;

namespace FrogPlayer.MediaEngine;

public sealed partial class LibVlcPlaybackEngine : IMediaPlaybackEngine, ILibVlcPlayerProvider
{
    private static readonly object InitLock = new();
    private static bool s_coreInitialized;

    private readonly IMediaEventBus _eventBus;
    private readonly ILogger<LibVlcPlaybackEngine> _logger;
    private readonly LibVLC _libVlc;
    private readonly MediaPlayer _mediaPlayer;
    private readonly Channel<Action> _callbackQueue;
    private readonly Task _workerTask;
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly ConcurrentDictionary<string, RendererItem> _discoveredRenderers = new(StringComparer.Ordinal);

    private Media? _currentNativeMedia;
    private Equalizer? _nativeEqualizer;
    private EqualizerPreset? _activeEqualizerPreset;
    private AspectRatioMode _activeAspectRatio = AspectRatioMode.Default;
    private VideoCropMode _activeCropMode = VideoCropMode.Default;
    private VideoScaleMode _activeScaleMode = VideoScaleMode.FitWindow;
    private DeinterlaceAlgorithm _activeDeinterlaceMode = DeinterlaceAlgorithm.Off;
    private VideoAdjustOptions _activeAdjustments = new();
    private AudioChannelMode _activeChannelMode = AudioChannelMode.Stereo;
    private long _lastPublishedTickMs = -1000;
    private readonly SemaphoreSlim _openLock = new(1, 1);
    private string? _lastEngineErrorLog;
    private int _subItemHopCount;
    private int _disposed;

    public LibVlcPlaybackEngine(IMediaEventBus eventBus, ILogger<LibVlcPlaybackEngine> logger)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(logger);

        _eventBus = eventBus;
        _logger = logger;

        EnsureCoreInitialized();

        _libVlc = new LibVLC(
            "--no-video-title-show",
            "--avcodec-hw=d3d11va",
            "--avcodec-threads=0",
            "--file-caching=1000",
            "--network-caching=1000",
            "--audio-resampler=soxr",
            "--audio-time-stretch",
            "--mmdevice-passthrough=0");
        _libVlc.SetUserAgent("FrogPlayer", "FrogPlayer/0.1.4 LibVLC/3.0.24");

        _libVlc.Log += OnNativeLog;
        _libVlc.SetDialogHandlers(
            (title, text) =>
            {
                _eventBus.Publish(new EngineLogMessageEvent(DateTime.UtcNow, "Error", "libvlc-dialog", $"{title}: {text}"));
                return Task.CompletedTask;
            },
            (dialog, title, text, defaultUser, askStore, token) =>
            {
                _eventBus.Publish(new EngineLogMessageEvent(DateTime.UtcNow, "Warning", "libvlc-auth", $"{title}: {text}"));
                dialog.Dismiss();
                return Task.CompletedTask;
            },
            (dialog, title, text, qType, cancelText, action1Text, action2Text, token) =>
            {
                _eventBus.Publish(new EngineLogMessageEvent(DateTime.UtcNow, "Notice", "libvlc-question", $"{title}: {text}"));
                dialog.Dismiss();
                return Task.CompletedTask;
            },
            (dialog, title, text, indeterminate, position, cancelText, token) => Task.CompletedTask,
            (dialog, position, text) => Task.CompletedTask);

        _mediaPlayer = new MediaPlayer(_libVlc)
        {
            Volume = (int)Math.Round(Volume * 100),
            Mute = IsMuted,
            EnableMouseInput = false,
            EnableKeyInput = false,
        };

        _callbackQueue = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions
        {
            SingleReader = true,
            AllowSynchronousContinuations = false,
        });

        _workerTask = Task.Run(ProcessCallbacksAsync);
        AttachEvents();
    }

    public MediaPlayer NativeMediaPlayer => _mediaPlayer;

    public PlaybackState State { get; private set; } = PlaybackState.Stopped;
    public MediaItem? CurrentMedia { get; private set; }
    public TimeSpan Position { get; private set; } = TimeSpan.Zero;
    public TimeSpan Duration { get; private set; } = TimeSpan.Zero;
    public double PlaybackSpeed { get; private set; } = 1.0;
    public double Volume { get; private set; } = 0.85;
    public bool IsMuted { get; private set; }
    public TimeSpan AudioDelay { get; private set; } = TimeSpan.Zero;
    public TimeSpan SubtitleDelay { get; private set; } = TimeSpan.Zero;
    public ABRepeatRange? ABRepeat { get; private set; }
    public int CurrentChapter => Volatile.Read(ref _disposed) == 0 ? _mediaPlayer.Chapter : -1;
    public bool UseHardwareDecoding { get; set; } = true;
    public string HardwareDecoderProfile { get; set; } = "Auto (D3D11VA)";
    public string AudioOutputEngine { get; set; } = "Auto";
    public string CinemaAudioMode { get; set; } = LibVlcDecoderOptionMapper.DefaultCinemaAudioMode;
    public int FileCachingMs { get; set; } = LibVlcDecoderOptionMapper.DefaultLocalFileCachingMs;
    public int NetworkCachingMs { get; set; } = 1000;
    public bool UseRtspOverTcp { get; set; }
    public bool IsNativeSubtitleRenderer => true;
    public VideoTransformMode VideoTransform { get; set; } = VideoTransformMode.None;
    public bool InvertColors { get; set; }
    public bool SepiaFilter { get; set; }
    public bool MirrorFilter { get; set; }
    public bool AudioNormalize { get; set; }
    public bool AudioKaraoke { get; set; }
    public AudioVisualizationMode AudioVisualization { get; set; } = AudioVisualizationMode.Off;
    public float SharpenSigma { get; set; }
    public float BlurSigma { get; set; }
    public VideoStylizeEffect StylizeEffect { get; set; } = VideoStylizeEffect.None;
    public AudioCompressorOptions AudioCompressor { get; set; } = new();
    public AudioSpatializerOptions AudioSpatializer { get; set; } = new();
    public bool StereoWidenerEnabled { get; set; }
    public bool MarqueeEnabled { get; set; }
    public string MarqueeText { get; set; } = "Frog Player";
    public bool WatermarkEnabled { get; set; }
    public string WatermarkFilePath { get; set; } = string.Empty;
    public int WatermarkOpacity { get; set; } = 200;
    public Viewpoint360Options ActiveViewpoint { get; private set; } = new();

    private TimeSpan? _pendingReloadSeekPosition;
    private bool _pendingReloadPauseAfterSeek;

    public async Task OpenAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();

        await _openLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            OpenCore(item, resetSubItemHops: true);
        }
        finally
        {
            _openLock.Release();
        }
    }

    private void OpenCore(MediaItem item, bool resetSubItemHops)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (resetSubItemHops)
        {
            _subItemHopCount = 0;
        }

        CurrentMedia = item;
        Position = TimeSpan.Zero;
        Duration = item.Duration;
        ABRepeat = null;
        _lastEngineErrorLog = null;
        _lastPublishedTickMs = -1000;
        TransitionTo(PlaybackState.Opening);

        var isStreamLocation = item.MediaType == FrogPlayer.Domain.Media.MediaType.Stream ||
                               item.SourceUri.Contains("://", StringComparison.Ordinal) ||
                               (Uri.TryCreate(item.SourceUri, UriKind.Absolute, out var uri) && !uri.IsFile);
        var fromType = isStreamLocation ? FromType.FromLocation : FromType.FromPath;

        var previousMedia = _currentNativeMedia;
        var nextMedia = new Media(_libVlc, item.SourceUri, fromType);
        ApplyMediaFilterOptions(nextMedia, item.MediaType == FrogPlayer.Domain.Media.MediaType.Stream);
        if (!string.IsNullOrWhiteSpace(item.AudioSlaveUri) &&
            Uri.TryCreate(item.AudioSlaveUri, UriKind.Absolute, out var slaveUri) &&
            (slaveUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             slaveUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
        {
            nextMedia.AddOption($":input-slave={slaveUri.AbsoluteUri}");
        }

        _currentNativeMedia = nextMedia;

        _mediaPlayer.Volume = (int)Math.Round(Volume * 100);
        _mediaPlayer.Mute = IsMuted;

        if (!_mediaPlayer.Play(nextMedia))
        {
            TransitionTo(PlaybackState.Error);
            var detail = string.IsNullOrWhiteSpace(_lastEngineErrorLog)
                ? $"LibVLC failed to open '{item.DisplayName}'."
                : $"Failed to open '{item.DisplayName}': {_lastEngineErrorLog}";
            _eventBus.Publish(new PlaybackErrorEvent(detail));
        }
        else
        {
            _mediaPlayer.SetRate((float)PlaybackSpeed);
        }

        previousMedia?.Dispose();
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
    }

    public Task PlayAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentMedia is null)
        {
            return Task.CompletedTask;
        }

        if (State == PlaybackState.Completed)
        {
            return OpenAsync(CurrentMedia, cancellationToken);
        }

        _mediaPlayer.Play();
        _mediaPlayer.SetRate((float)PlaybackSpeed);
        return Task.CompletedTask;
    }

    public Task PauseAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (_mediaPlayer.CanPause)
        {
            _mediaPlayer.SetPause(true);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        _mediaPlayer.Stop();
        Position = TimeSpan.Zero;
        ABRepeat = null;
        TransitionTo(PlaybackState.Stopped);
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentMedia is null)
        {
            return Task.CompletedTask;
        }

        var clamped = position < TimeSpan.Zero
            ? TimeSpan.Zero
            : (Duration > TimeSpan.Zero && position > Duration ? Duration : position);

        if (_mediaPlayer.IsSeekable)
        {
            _mediaPlayer.Time = (long)clamped.TotalMilliseconds;
        }

        Position = clamped;
        _lastPublishedTickMs = (long)clamped.TotalMilliseconds;
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
        return Task.CompletedTask;
    }

    public void StepFrame()
    {
        if (Volatile.Read(ref _disposed) == 0 && CurrentMedia is not null)
        {
            _mediaPlayer.NextFrame();
        }
    }

    public void SetPlaybackSpeed(double speed)
    {
        PlaybackSpeed = Math.Clamp(speed, 0.25, 4.0);
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.SetRate((float)PlaybackSpeed);
        }
    }

    public void SetVolume(double volume)
    {
        Volume = Math.Clamp(volume, AudioLevels.MinVolume, AudioLevels.MaxVolume);
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.Volume = (int)Math.Round(Volume * 100);
        }
    }

    public void SetMuted(bool muted)
    {
        IsMuted = muted;
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.Mute = muted;
        }
    }

    public void SetAudioDelay(TimeSpan delay)
    {
        AudioDelay = delay;
        if (Volatile.Read(ref _disposed) == 0)
        {
            var microseconds = (long)Math.Round(delay.TotalMilliseconds * 1000.0);
            _mediaPlayer.SetAudioDelay(microseconds);
        }
    }

    public void SetSubtitleDelay(TimeSpan delay)
    {
        SubtitleDelay = delay;
        if (Volatile.Read(ref _disposed) == 0)
        {
            var microseconds = (long)Math.Round(delay.TotalMilliseconds * 1000.0);
            _mediaPlayer.SetSpuDelay(microseconds);
        }
    }

    public void SetAudioChannelMode(AudioChannelMode mode)
    {
        _activeChannelMode = mode;
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var mapped = mode switch
        {
            AudioChannelMode.ReverseStereo => AudioOutputChannel.RStereo,
            AudioChannelMode.Left => AudioOutputChannel.Left,
            AudioChannelMode.Right => AudioOutputChannel.Right,
            AudioChannelMode.Dolby => AudioOutputChannel.Dolbys,
            _ => AudioOutputChannel.Stereo,
        };
        _mediaPlayer.SetChannel(mapped);
    }

    public IReadOnlyList<AudioDeviceInfo> GetAudioOutputDevices()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return Array.Empty<AudioDeviceInfo>();
        }

        var current = _mediaPlayer.OutputDevice;
        var results = new Dictionary<string, AudioDeviceInfo>(StringComparer.OrdinalIgnoreCase);

        if (_mediaPlayer.AudioOutputDeviceEnum is { } activeDevices)
        {
            foreach (var d in activeDevices)
            {
                if (!string.IsNullOrWhiteSpace(d.DeviceIdentifier))
                {
                    results[d.DeviceIdentifier] = new AudioDeviceInfo(
                        d.DeviceIdentifier,
                        string.IsNullOrWhiteSpace(d.Description) ? d.DeviceIdentifier : d.Description,
                        string.Equals(d.DeviceIdentifier, current, StringComparison.Ordinal),
                        2);
                }
            }
        }

        if (results.Count == 0)
        {
            var mmDevices = _libVlc.AudioOutputDevices("mmdevice");
            if (mmDevices is not null)
            {
                foreach (var d in mmDevices)
                {
                    if (!string.IsNullOrWhiteSpace(d.DeviceIdentifier) && !results.ContainsKey(d.DeviceIdentifier))
                    {
                        results[d.DeviceIdentifier] = new AudioDeviceInfo(
                            d.DeviceIdentifier,
                            string.IsNullOrWhiteSpace(d.Description) ? d.DeviceIdentifier : d.Description,
                            string.Equals(d.DeviceIdentifier, current, StringComparison.Ordinal),
                            2);
                    }
                }
            }
        }

        return results.Values.ToArray();
    }

    public void SetAudioOutputDevice(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.SetAudioOutput("mmdevice");
            _mediaPlayer.SetOutputDevice(deviceId, "mmdevice");
        }
    }

    public bool TrySetABRepeat(TimeSpan pointA, TimeSpan pointB)
    {
        var candidate = new ABRepeatRange(pointA, pointB);
        if (!candidate.IsValid)
        {
            return false;
        }

        ABRepeat = candidate;
        return true;
    }

    public void ClearABRepeat() => ABRepeat = null;

    public void ApplyEqualizer(EqualizerPreset? preset)
    {
        _activeEqualizerPreset = preset;
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (preset is null)
        {
            _mediaPlayer.UnsetEqualizer();
            return;
        }

        _nativeEqualizer ??= new Equalizer();
        _nativeEqualizer.SetPreamp((float)Math.Clamp(preset.PreAmpDb, -12.0, 12.0));
        var count = Math.Min(10, preset.BandGainsDb.Count);
        for (uint i = 0; i < count; i++)
        {
            _nativeEqualizer.SetAmp((float)Math.Clamp(preset.BandGainsDb[(int)i], -12.0, 12.0), i);
        }

        _mediaPlayer.SetEqualizer(_nativeEqualizer);
    }

    public void SetAspectRatio(AspectRatioMode aspectRatio)
    {
        _activeAspectRatio = aspectRatio;
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _mediaPlayer.AspectRatio = VideoPipelinePolicy.ToAspectRatioString(aspectRatio);
    }

    public void SetCropMode(VideoCropMode crop)
    {
        _activeCropMode = crop;
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.CropGeometry = VideoPipelinePolicy.ToCropGeometry(crop);
        }
    }

    public void SetVideoScale(VideoScaleMode scale)
    {
        _activeScaleMode = scale;
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.Scale = VideoPipelinePolicy.ToScaleFactor(scale);
        }
    }

    public void SetDeinterlace(bool enabled) =>
        SetDeinterlaceMode(enabled ? DeinterlaceAlgorithm.Yadif : DeinterlaceAlgorithm.Off);

    public void SetDeinterlaceMode(DeinterlaceAlgorithm mode)
    {
        _activeDeinterlaceMode = mode;
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _mediaPlayer.SetDeinterlace(VideoPipelinePolicy.ToDeinterlaceFilterName(mode));
    }

    public void SetVideoAdjustments(VideoAdjustOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var normalized = options.Normalize();
        _activeAdjustments = normalized;
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _mediaPlayer.SetAdjustInt(VideoAdjustOption.Enable, normalized.IsEnabled ? 1 : 0);
        if (normalized.IsEnabled)
        {
            _mediaPlayer.SetAdjustFloat(VideoAdjustOption.Contrast, normalized.Contrast);
            _mediaPlayer.SetAdjustFloat(VideoAdjustOption.Brightness, normalized.Brightness);
            _mediaPlayer.SetAdjustFloat(VideoAdjustOption.Hue, normalized.Hue);
            _mediaPlayer.SetAdjustFloat(VideoAdjustOption.Saturation, normalized.Saturation);
            _mediaPlayer.SetAdjustFloat(VideoAdjustOption.Gamma, normalized.Gamma);
        }
    }

    public bool TakeSnapshot(string outputFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFilePath);
        if (Volatile.Read(ref _disposed) != 0 || CurrentMedia is null)
        {
            return false;
        }

        var fullPath = Path.GetFullPath(outputFilePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        return _mediaPlayer.TakeSnapshot(0, fullPath, 0, 0);
    }

    public IReadOnlyList<AudioTrackInfo> GetAudioTracks()
    {
        var descriptions = _mediaPlayer.AudioTrackDescription;
        if (Volatile.Read(ref _disposed) != 0 || descriptions is null)
        {
            return Array.Empty<AudioTrackInfo>();
        }

        var mediaTracks = _currentNativeMedia?.Tracks?
            .Where(static track => track.TrackType == TrackType.Audio)
            .ToDictionary(static track => track.Id);

        return descriptions
            .Select(t =>
            {
                var mediaTrack = mediaTracks?.GetValueOrDefault(t.Id);
                var audio = mediaTrack?.Data.Audio;
                var language = mediaTrack?.Language;

                return new AudioTrackInfo(
                    t.Id,
                    string.IsNullOrWhiteSpace(language) ? "und" : language,
                    t.Name ?? $"Track {t.Id}",
                    audio.HasValue ? checked((int)audio.Value.Channels) : 0,
                    audio.HasValue ? checked((int)audio.Value.Rate) : 0);
            })
            .ToArray();
    }

    public void SetAudioTrack(int trackId)
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.SetAudioTrack(trackId);
        }
    }

    public IReadOnlyList<VideoTrackInfo> GetVideoTracks()
    {
        if (Volatile.Read(ref _disposed) != 0 || _mediaPlayer.VideoTrackDescription is null)
        {
            return Array.Empty<VideoTrackInfo>();
        }

        return _mediaPlayer.VideoTrackDescription
            .Select(static t => new VideoTrackInfo(t.Id, t.Name ?? $"Video {t.Id}"))
            .ToArray();
    }

    public void SetVideoTrack(int trackId)
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.SetVideoTrack(trackId);
        }
    }

    public IReadOnlyList<SubtitleTrackInfo> GetSubtitleTracks()
    {
        if (Volatile.Read(ref _disposed) != 0 || _mediaPlayer.SpuDescription is null)
        {
            return Array.Empty<SubtitleTrackInfo>();
        }

        return _mediaPlayer.SpuDescription
            .Select(static t => new SubtitleTrackInfo(t.Id, "und", t.Name ?? $"Subtitle {t.Id}", false))
            .ToArray();
    }

    public void SetSubtitleTrack(int trackId)
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.SetSpu(trackId);
        }
    }

    public bool AddSubtitleFile(string filePath)
    {
        if (Volatile.Read(ref _disposed) != 0 || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return false;
        }

        var uri = new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
        return _mediaPlayer.AddSlave(MediaSlaveType.Subtitle, uri, true);
    }

    public IReadOnlyList<TitleInfo> GetTitles()
    {
        if (Volatile.Read(ref _disposed) != 0 || _mediaPlayer.TitleDescription is null)
        {
            return Array.Empty<TitleInfo>();
        }

        return _mediaPlayer.TitleDescription
            .Select((t, idx) => new TitleInfo(
                t.Id >= 0 ? t.Id : idx,
                string.IsNullOrWhiteSpace(t.Name) ? $"Title {idx + 1}" : t.Name,
                TimeSpan.Zero))
            .ToArray();
    }

    public void SetTitle(int index)
    {
        if (Volatile.Read(ref _disposed) == 0 && index >= 0)
        {
            _mediaPlayer.Title = index;
        }
    }

    public IReadOnlyList<ChapterInfo> GetChapters()
    {
        if (Volatile.Read(ref _disposed) != 0 || _mediaPlayer.ChapterCount <= 0)
        {
            return Array.Empty<ChapterInfo>();
        }

        var titleIndex = _mediaPlayer.Title >= 0 ? _mediaPlayer.Title : 0;
        var descriptions = _mediaPlayer.FullChapterDescriptions(titleIndex);
        if (descriptions is null || descriptions.Length == 0)
        {
            return Array.Empty<ChapterInfo>();
        }

        return descriptions
            .Select((c, idx) => new ChapterInfo(
                idx,
                string.IsNullOrWhiteSpace(c.Name) ? $"Chapter {idx + 1}" : c.Name,
                TimeSpan.FromMilliseconds(Math.Max(0, c.TimeOffset)),
                TimeSpan.FromMilliseconds(Math.Max(0, c.Duration))))
            .ToArray();
    }

    public void SetChapter(int index)
    {
        if (Volatile.Read(ref _disposed) == 0 && index >= 0)
        {
            _mediaPlayer.Chapter = index;
        }
    }

    public void NextChapter()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.NextChapter();
        }
    }

    public void PreviousChapter()
    {
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.PreviousChapter();
        }
    }

    public async Task<IReadOnlyList<RendererDeviceInfo>> DiscoverRenderersAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        ClearDiscoveredRenderers();
        using var discoverer = new RendererDiscoverer(_libVlc, "microdns_renderer");
        var found = new ConcurrentDictionary<string, RendererDeviceInfo>(StringComparer.Ordinal);

        discoverer.ItemAdded += (_, args) =>
        {
            var item = args.RendererItem;
            if (item is null || string.IsNullOrWhiteSpace(item.Name))
            {
                return;
            }

            _discoveredRenderers[item.Name] = item;
            found[item.Name] = new RendererDeviceInfo(item.Name, item.Type ?? "renderer", item.CanRenderVideo, item.CanRenderAudio);
        };

        if (discoverer.Start())
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                discoverer.Stop();
            }
        }

        return found.Values.OrderBy(static r => r.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public bool SetRenderer(string? rendererName)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(rendererName))
        {
            return _mediaPlayer.SetRenderer(null);
        }

        return _discoveredRenderers.TryGetValue(rendererName, out var item) && _mediaPlayer.SetRenderer(item);
    }

    public void SetViewpoint(Viewpoint360Options viewpoint)
    {
        ArgumentNullException.ThrowIfNull(viewpoint);
        var normalized = viewpoint.Normalize();
        ActiveViewpoint = normalized;
        if (Volatile.Read(ref _disposed) == 0)
        {
            _mediaPlayer.UpdateViewpoint(normalized.Yaw, normalized.Pitch, normalized.Roll, normalized.Fov, absolute: true);
        }
    }

    public void NavigateDiscMenu(int navigationMode)
    {
        if (Volatile.Read(ref _disposed) == 0 && navigationMode >= 0)
        {
            _mediaPlayer.Navigate((uint)navigationMode);
        }
    }

    public bool SaveMediaMetadata(string title, string artist, string album, string genre)
    {
        if (Volatile.Read(ref _disposed) != 0 || _currentNativeMedia is null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            _currentNativeMedia.SetMeta(MetadataType.Title, title.Trim());
        }

        if (artist is not null && !string.Equals(artist, "—", StringComparison.Ordinal))
        {
            _currentNativeMedia.SetMeta(MetadataType.Artist, artist.Trim());
        }

        if (album is not null && !string.Equals(album, "—", StringComparison.Ordinal))
        {
            _currentNativeMedia.SetMeta(MetadataType.Album, album.Trim());
        }

        if (genre is not null && !string.Equals(genre, "—", StringComparison.Ordinal))
        {
            _currentNativeMedia.SetMeta(MetadataType.Genre, genre.Trim());
        }

        return _currentNativeMedia.SaveMeta();
    }

    public IReadOnlyList<ServiceDiscoveryCategoryInfo> GetAvailableServiceDiscoveries()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return Array.Empty<ServiceDiscoveryCategoryInfo>();
        }

        var results = new List<ServiceDiscoveryCategoryInfo>();
        foreach (var cat in Enum.GetValues<MediaDiscovererCategory>())
        {
            var items = _libVlc.MediaDiscoverers(cat);
            if (items is null)
            {
                continue;
            }

            foreach (var d in items)
            {
                if (!string.IsNullOrWhiteSpace(d.Name))
                {
                    results.Add(new ServiceDiscoveryCategoryInfo(
                        d.Name,
                        string.IsNullOrWhiteSpace(d.LongName) ? d.Name : d.LongName,
                        cat.ToString()));
                }
            }
        }

        return results;
    }

    public async Task<IReadOnlyList<DiscoveredServiceMedia>> DiscoverServicesAsync(string serviceName, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            return Array.Empty<DiscoveredServiceMedia>();
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var discoverer = new MediaDiscoverer(_libVlc, serviceName.Trim());
        var collected = new ConcurrentDictionary<string, DiscoveredServiceMedia>(StringComparer.OrdinalIgnoreCase);

        void CaptureMedia(Media? media)
        {
            if (media is null || string.IsNullOrWhiteSpace(media.Mrl))
            {
                return;
            }

            var title = media.Meta(MetadataType.Title);
            collected[media.Mrl] = new DiscoveredServiceMedia(
                string.IsNullOrWhiteSpace(title) ? media.Mrl : title,
                media.Mrl,
                serviceName);
        }

        if (discoverer.MediaList is { } earlyList)
        {
            earlyList.ItemAdded += (_, args) => CaptureMedia(args.Media);
        }

        if (discoverer.Start())
        {
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(2200), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                discoverer.Stop();
            }

            if (discoverer.MediaList is { } finalList)
            {
                foreach (var media in finalList)
                {
                    CaptureMedia(media);
                }
            }
        }

        return collected.Values.OrderBy(static i => i.Title, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public LiveMediaTelemetry GetLiveTelemetry()
    {
        if (Volatile.Read(ref _disposed) != 0 || _currentNativeMedia is null)
        {
            return new LiveMediaTelemetry(null, 0, 0, 0, null, 0, 0, 0, 0, 0, 0);
        }

        uint width = 0;
        uint height = 0;
        _mediaPlayer.Size(0, ref width, ref height);

        string? videoCodec = null;
        string? audioCodec = null;
        int channels = 0;
        int sampleRate = 0;
        double fps = _mediaPlayer.Fps;

        var tracks = _currentNativeMedia.Tracks;
        if (tracks is not null)
        {
            foreach (var track in tracks)
            {
                if (track.TrackType == TrackType.Video && videoCodec is null)
                {
                    videoCodec = DecodeFourCc(track.Codec);
                    if (width == 0)
                    {
                        width = track.Data.Video.Width;
                        height = track.Data.Video.Height;
                    }

                    if (fps <= 0 && track.Data.Video.FrameRateDen > 0)
                    {
                        fps = (double)track.Data.Video.FrameRateNum / track.Data.Video.FrameRateDen;
                    }
                }
                else if (track.TrackType == TrackType.Audio && audioCodec is null)
                {
                    audioCodec = DecodeFourCc(track.Codec);
                    channels = (int)track.Data.Audio.Channels;
                    sampleRate = (int)track.Data.Audio.Rate;
                }
            }
        }

        var stats = _currentNativeMedia.Statistics;
        return new LiveMediaTelemetry(
            videoCodec,
            (int)width,
            (int)height,
            fps,
            audioCodec,
            channels,
            sampleRate,
            stats.ReadBytes,
            Math.Round(stats.DemuxBitrate * 8000.0, 1),
            stats.DecodedVideo,
            stats.LostPictures,
            Math.Round(stats.InputBitrate * 8000.0, 1),
            stats.DecodedAudio,
            stats.PlayedAudioBuffers,
            stats.LostAudioBuffers,
            stats.DisplayedPictures);
    }

    public Task ReloadWithUpdatedFiltersAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0 || CurrentMedia is null)
        {
            return Task.CompletedTask;
        }

        if (State is PlaybackState.Playing or PlaybackState.Paused)
        {
            _pendingReloadSeekPosition = Position;
            _pendingReloadPauseAfterSeek = State == PlaybackState.Paused;
            return OpenAsync(CurrentMedia, cancellationToken);
        }

        return Task.CompletedTask;
    }

    private void ApplyMediaFilterOptions(Media media, bool isStream)
    {
        foreach (var opt in LibVlcDecoderOptionMapper.BuildDecoderOptions(UseHardwareDecoding, HardwareDecoderProfile))
        {
            media.AddOption(opt);
        }

        var aoutOpt = LibVlcDecoderOptionMapper.ResolveAudioOutputOption(AudioOutputEngine);
        if (!string.IsNullOrEmpty(aoutOpt))
        {
            media.AddOption(aoutOpt);
        }

        var cinemaOptions = LibVlcDecoderOptionMapper.BuildCinemaAudioOptions(CinemaAudioMode, out var forceDialogueBoost);
        foreach (var cinemaOpt in cinemaOptions)
        {
            media.AddOption(cinemaOpt);
        }

        long fileSizeBytes = 0;
        if (!isStream && CurrentMedia is not null)
        {
            try
            {
                if (File.Exists(CurrentMedia.SourceUri))
                {
                    fileSizeBytes = new FileInfo(CurrentMedia.SourceUri).Length;
                }
            }
            catch (IOException)
            {
                fileSizeBytes = 0;
            }
            catch (UnauthorizedAccessException)
            {
                fileSizeBytes = 0;
            }
        }

        var effectiveFileCache = LibVlcDecoderOptionMapper.ResolveEffectiveFileCachingMs(FileCachingMs, fileSizeBytes);
        media.AddOption(string.Create(CultureInfo.InvariantCulture, $":file-caching={effectiveFileCache}"));

        if (NetworkCachingMs > 0)
        {
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":network-caching={Math.Clamp(NetworkCachingMs, 100, 10000)}"));
        }

        if (isStream)
        {
            media.AddOption(":http-reconnect");
            media.AddOption(":http-forward-cookies");
            media.AddOption(":http-continuous");
            if (UseRtspOverTcp)
            {
                media.AddOption(":rtsp-tcp");
            }
        }

        // Cinema Dialogue Boost ensures IMAX/4K 5.1 & 7.1 tracks stay audible on speakers/headphones
        // without deafening explosions.
        var applyNormalize = AudioNormalize || forceDialogueBoost;
        var applyCompressor = AudioCompressor.IsEnabled || forceDialogueBoost;

        var videoFilters = new List<string>(8);
        if (VideoTransform != VideoTransformMode.None)
        {
            videoFilters.Add("transform");
            var transformType = VideoPipelinePolicy.ToTransformTypeString(VideoTransform);
            if (!string.IsNullOrEmpty(transformType))
            {
                media.AddOption($":transform-type={transformType}");
            }
        }

        if (InvertColors)
        {
            videoFilters.Add("invert");
        }

        if (SepiaFilter)
        {
            videoFilters.Add("sepia");
        }

        if (MirrorFilter)
        {
            videoFilters.Add("mirror");
        }

        if (SharpenSigma > 0.01f)
        {
            videoFilters.Add("sharpen");
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":sharpen-sigma={Math.Clamp(SharpenSigma, 0.0f, 2.0f):0.00}"));
        }

        if (BlurSigma > 0.01f)
        {
            videoFilters.Add("gaussianblur");
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":gaussianblur-sigma={Math.Clamp(BlurSigma, 0.01f, 5.0f):0.00}"));
        }

        var stylize = VideoPipelinePolicy.ToStylizeFilterName(StylizeEffect);
        if (!string.IsNullOrEmpty(stylize))
        {
            videoFilters.Add(stylize);
        }

        if (videoFilters.Count > 0)
        {
            media.AddOption($":video-filter={string.Join(':', videoFilters)}");
        }

        var audioFilters = new List<string>(6);
        if (applyNormalize)
        {
            audioFilters.Add("normvol");
        }

        if (AudioKaraoke)
        {
            audioFilters.Add("karaoke");
        }

        if (applyCompressor)
        {
            var c = AudioCompressor.IsEnabled
                ? AudioCompressor.Normalize()
                : new AudioCompressorOptions(IsEnabled: true, ThresholdDb: -16.0f, Ratio: 4.5f, MakeupGainDb: 6.5f);
            audioFilters.Add("compressor");
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":compressor-threshold={c.ThresholdDb:0.0}"));
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":compressor-ratio={c.Ratio:0.0}"));
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":compressor-makeup-gain={c.MakeupGainDb:0.0}"));
        }

        if (AudioSpatializer.IsEnabled)
        {
            var s = AudioSpatializer.Normalize();
            audioFilters.Add("spatializer");
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":spatializer-roomsize={s.RoomSize:0.00}"));
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":spatializer-width={s.Width:0.00}"));
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":spatializer-wet={s.Wet:0.00}"));
        }

        if (StereoWidenerEnabled)
        {
            audioFilters.Add("stereo_widen");
        }

        if (audioFilters.Count > 0)
        {
            media.AddOption($":audio-filter={string.Join(':', audioFilters)}");
        }

        var subSources = new List<string>(2);
        if (MarqueeEnabled && !string.IsNullOrWhiteSpace(MarqueeText))
        {
            subSources.Add("marq");
            media.AddOption($":marq-marquee={MarqueeText.Trim()}");
            media.AddOption(":marq-position=5");
            media.AddOption(":marq-size=22");
            media.AddOption(":marq-opacity=220");
            media.AddOption(":marq-color=16777215");
        }

        if (WatermarkEnabled && !string.IsNullOrWhiteSpace(WatermarkFilePath) && File.Exists(WatermarkFilePath))
        {
            subSources.Add("logo");
            media.AddOption($":logo-file={Path.GetFullPath(WatermarkFilePath)}");
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":logo-opacity={Math.Clamp(WatermarkOpacity, 0, 255)}"));
            media.AddOption(":logo-position=6");
        }

        if (subSources.Count > 0)
        {
            media.AddOption($":sub-source={string.Join(':', subSources)}");
        }

        var vizEffect = VideoPipelinePolicy.ToVisualizationEffectName(AudioVisualization);
        if (!string.IsNullOrEmpty(vizEffect))
        {
            media.AddOption(":audio-visual=visual");
            media.AddOption($":effect-list={vizEffect}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        DetachEvents();
        _libVlc.UnsetDialogHandlers();
        _libVlc.Log -= OnNativeLog;
        _callbackQueue.Writer.TryComplete();
        await _disposeCts.CancelAsync().ConfigureAwait(false);

        try
        {
            await _workerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown.
        }

        ClearDiscoveredRenderers();
        _mediaPlayer.Stop();
        _mediaPlayer.UnsetEqualizer();
        _nativeEqualizer?.Dispose();
        _nativeEqualizer = null;
        _currentNativeMedia?.Dispose();
        _currentNativeMedia = null;
        _mediaPlayer.Dispose();
        _libVlc.Dispose();
        _disposeCts.Dispose();
        _openLock.Dispose();
    }

    private void ClearDiscoveredRenderers()
    {
        foreach (var kv in _discoveredRenderers)
        {
            kv.Value.Dispose();
        }

        _discoveredRenderers.Clear();
    }

    private static string? DecodeFourCc(uint fourcc)
    {
        if (fourcc == 0)
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, fourcc);
        var sb = new StringBuilder(4);
        foreach (var b in bytes)
        {
            if (b >= 32 && b <= 126)
            {
                sb.Append((char)b);
            }
        }

        return sb.Length > 0 ? sb.ToString().Trim() : $"0x{fourcc:X8}";
    }

    private static void EnsureCoreInitialized()
    {
        lock (InitLock)
        {
            if (!s_coreInitialized)
            {
                LibVLCSharp.Shared.Core.Initialize();
                s_coreInitialized = true;
            }
        }
    }

    private void AttachEvents()
    {
        _mediaPlayer.Playing += OnNativePlaying;
        _mediaPlayer.Paused += OnNativePaused;
        _mediaPlayer.Stopped += OnNativeStopped;
        _mediaPlayer.EndReached += OnNativeEndReached;
        _mediaPlayer.EncounteredError += OnNativeEncounteredError;
        _mediaPlayer.TimeChanged += OnNativeTimeChanged;
        _mediaPlayer.LengthChanged += OnNativeLengthChanged;
        _mediaPlayer.Buffering += OnNativeBuffering;
    }

    private void DetachEvents()
    {
        _mediaPlayer.Playing -= OnNativePlaying;
        _mediaPlayer.Paused -= OnNativePaused;
        _mediaPlayer.Stopped -= OnNativeStopped;
        _mediaPlayer.EndReached -= OnNativeEndReached;
        _mediaPlayer.EncounteredError -= OnNativeEncounteredError;
        _mediaPlayer.TimeChanged -= OnNativeTimeChanged;
        _mediaPlayer.LengthChanged -= OnNativeLengthChanged;
        _mediaPlayer.Buffering -= OnNativeBuffering;
    }

    private void OnNativePlaying(object? sender, EventArgs e) =>
        EnqueueCallback(() =>
        {
            ReapplyActivePipelineSettings();
            var restorePos = _pendingReloadSeekPosition;
            var pauseAfter = _pendingReloadPauseAfterSeek;
            _pendingReloadSeekPosition = null;
            _pendingReloadPauseAfterSeek = false;
            if (restorePos is { } target && target > TimeSpan.FromMilliseconds(200) && _mediaPlayer.IsSeekable)
            {
                _mediaPlayer.Time = (long)target.TotalMilliseconds;
                Position = target;
                _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
            }

            if (pauseAfter && _mediaPlayer.CanPause)
            {
                _mediaPlayer.SetPause(true);
            }

            _lastEngineErrorLog = null;
            TransitionTo(PlaybackState.Playing);
        });

    private void ReapplyActivePipelineSettings()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _mediaPlayer.SetRate((float)PlaybackSpeed);
        ApplyEqualizer(_activeEqualizerPreset);
        SetAudioDelay(AudioDelay);
        SetAudioChannelMode(_activeChannelMode);
        SetAspectRatio(_activeAspectRatio);
        SetCropMode(_activeCropMode);
        SetVideoScale(_activeScaleMode);
        SetDeinterlaceMode(_activeDeinterlaceMode);
        SetVideoAdjustments(_activeAdjustments);
        SetSubtitleDelay(SubtitleDelay);
        ApplyLiveOverlaysAndViewpoint();
    }

    private void ApplyLiveOverlaysAndViewpoint()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (MarqueeEnabled && !string.IsNullOrWhiteSpace(MarqueeText))
        {
            _mediaPlayer.SetMarqueeInt(VideoMarqueeOption.Enable, 1);
            _mediaPlayer.SetMarqueeString(VideoMarqueeOption.Text, MarqueeText.Trim());
            _mediaPlayer.SetMarqueeInt(VideoMarqueeOption.Size, 22);
            _mediaPlayer.SetMarqueeInt(VideoMarqueeOption.Opacity, 220);
        }
        else
        {
            _mediaPlayer.SetMarqueeInt(VideoMarqueeOption.Enable, 0);
        }

        if (WatermarkEnabled && !string.IsNullOrWhiteSpace(WatermarkFilePath) && File.Exists(WatermarkFilePath))
        {
            _mediaPlayer.SetLogoInt(VideoLogoOption.Enable, 1);
            _mediaPlayer.SetLogoString(VideoLogoOption.File, Path.GetFullPath(WatermarkFilePath));
            _mediaPlayer.SetLogoInt(VideoLogoOption.Opacity, Math.Clamp(WatermarkOpacity, 0, 255));
        }
        else
        {
            _mediaPlayer.SetLogoInt(VideoLogoOption.Enable, 0);
        }

        if (Math.Abs(ActiveViewpoint.Yaw) > 0.01f ||
            Math.Abs(ActiveViewpoint.Pitch) > 0.01f ||
            Math.Abs(ActiveViewpoint.Roll) > 0.01f ||
            Math.Abs(ActiveViewpoint.Fov - 80.0f) > 0.01f)
        {
            _mediaPlayer.UpdateViewpoint(ActiveViewpoint.Yaw, ActiveViewpoint.Pitch, ActiveViewpoint.Roll, ActiveViewpoint.Fov, absolute: true);
        }
    }

    private void OnNativeLog(object? sender, LogEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0 || string.IsNullOrWhiteSpace(e.Message))
        {
            return;
        }

        if (e.Level == LibVLCSharp.Shared.LogLevel.Error)
        {
            if (string.IsNullOrWhiteSpace(_lastEngineErrorLog) ||
                !LibVlcErrorFormatter.IsSecondaryDemuxProbeNoise(e.Module, e.Message))
            {
                _lastEngineErrorLog = $"{e.Module}: {e.Message}";
            }
        }

        _eventBus.Publish(new EngineLogMessageEvent(
            DateTime.UtcNow,
            e.Level.ToString(),
            e.Module ?? "libvlc",
            e.Message));
    }

    private void OnNativePaused(object? sender, EventArgs e) =>
        EnqueueCallback(() => TransitionTo(PlaybackState.Paused));

    private void OnNativeStopped(object? sender, EventArgs e) =>
        EnqueueCallback(() =>
        {
            if (State is not PlaybackState.Completed and not PlaybackState.Error)
            {
                TransitionTo(PlaybackState.Stopped);
            }
        });

    private void OnNativeEndReached(object? sender, EventArgs e) =>
        EnqueueCallback(() =>
        {
            var expandedChild = TryResolvePlayableSubItem();
            if (expandedChild is not null)
            {
                OpenCore(expandedChild, resetSubItemHops: false);
                return;
            }

            Position = Duration;
            TransitionTo(PlaybackState.Completed);
            _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
        });

    private MediaItem? TryResolvePlayableSubItem()
    {
        if (_currentNativeMedia is null || _subItemHopCount >= 4)
        {
            return null;
        }

        var subItems = _currentNativeMedia.SubItems;
        if (subItems is null || subItems.Count <= 0)
        {
            return null;
        }

        var currentUri = CurrentMedia?.SourceUri;
        foreach (var sub in subItems)
        {
            var mrl = sub?.Mrl;
            if (!string.IsNullOrWhiteSpace(mrl) &&
                !string.Equals(mrl, currentUri, StringComparison.OrdinalIgnoreCase))
            {
                _subItemHopCount++;
                var metaTitle = sub!.Meta(MetadataType.Title);
                var display = string.IsNullOrWhiteSpace(metaTitle)
                    ? (CurrentMedia?.DisplayName ?? mrl)
                    : metaTitle;
                return new MediaItem(Guid.NewGuid(), mrl, display, FrogPlayer.Domain.Media.MediaType.Stream, TimeSpan.Zero);
            }
        }

        return null;
    }

    private void OnNativeEncounteredError(object? sender, EventArgs e) =>
        EnqueueCallback(() =>
        {
            TransitionTo(PlaybackState.Error);
            LogPlaybackError(_logger, CurrentMedia?.DisplayName);
            var detail = LibVlcErrorFormatter.FormatFriendlyError(CurrentMedia?.DisplayName, _lastEngineErrorLog);
            _eventBus.Publish(new PlaybackErrorEvent(detail));
        });

    private void OnNativeBuffering(object? sender, MediaPlayerBufferingEventArgs e)
    {
        var cache = e.Cache;
        EnqueueCallback(() =>
        {
            _eventBus.Publish(new PlaybackBufferingEvent(cache));
        });
    }

    private void OnNativeTimeChanged(object? sender, MediaPlayerTimeChangedEventArgs e)
    {
        var ms = e.Time;
        EnqueueCallback(() =>
        {
            var pos = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            if (ABRepeat is { IsValid: true } ab && pos >= ab.PointB)
            {
                _mediaPlayer.Time = (long)ab.PointA.TotalMilliseconds;
                pos = ab.PointA;
            }

            Position = pos;
            if (Math.Abs(ms - _lastPublishedTickMs) >= 33)
            {
                _lastPublishedTickMs = ms;
                _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
            }
        });
    }

    private void OnNativeLengthChanged(object? sender, MediaPlayerLengthChangedEventArgs e)
    {
        var lenMs = e.Length;
        EnqueueCallback(() =>
        {
            if (lenMs > 0)
            {
                Duration = TimeSpan.FromMilliseconds(lenMs);
                _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
            }
        });
    }

    private void EnqueueCallback(Action action) => _callbackQueue.Writer.TryWrite(action);

    private async Task ProcessCallbacksAsync()
    {
        await foreach (var work in _callbackQueue.Reader.ReadAllAsync(_disposeCts.Token).ConfigureAwait(false))
        {
            try
            {
                work();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogCallbackException(_logger, ex);
            }
        }
    }

    private void TransitionTo(PlaybackState next)
    {
        var prev = State;
        if (prev == next)
        {
            return;
        }

        State = next;
        _eventBus.Publish(new PlaybackStateChangedEvent(prev, next, CurrentMedia));
    }

    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "LibVLC encountered a playback error for {Media}.")]
    private static partial void LogPlaybackError(ILogger logger, string? media);

    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "Unhandled exception inside LibVLC callback dispatcher.")]
    private static partial void LogCallbackException(ILogger logger, Exception exception);
}
