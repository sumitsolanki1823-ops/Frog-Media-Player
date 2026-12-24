using FrogPlayer.AudioEngine;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.VideoEngine;

namespace FrogPlayer.MediaEngine;

public sealed record PlaybackStateChangedEvent(PlaybackState Previous, PlaybackState Current, MediaItem? Item);

public sealed record PlaybackPositionChangedEvent(TimeSpan Position, TimeSpan Duration);

public sealed record PlaybackErrorEvent(string Message);

public sealed record PlaybackBufferingEvent(float CachePercent);

public sealed record ChapterInfo(int Index, string Name, TimeSpan StartTime, TimeSpan Duration);

public sealed record TitleInfo(int Index, string Name, TimeSpan Duration);

public sealed record VideoTrackInfo(int Id, string Label);

public sealed record BookmarkEntry(Guid Id, string SourceUri, string Label, TimeSpan Position);

public sealed record EngineLogMessageEvent(DateTime TimestampUtc, string Level, string Module, string Message);

public sealed record RendererDeviceInfo(string Name, string Type, bool CanRenderVideo, bool CanRenderAudio);

public sealed record ServiceDiscoveryCategoryInfo(string Name, string LongName, string Category);

public sealed record DiscoveredServiceMedia(string Title, string Uri, string ServiceName);

public sealed record LiveMediaTelemetry(
    string? VideoCodec,
    int Width,
    int Height,
    double Fps,
    string? AudioCodec,
    int AudioChannels,
    int AudioSampleRate,
    long ReadBytes,
    double DemuxBitrateKbps,
    int DecodedVideoFrames,
    int LostVideoFrames,
    double InputBitrateKbps = 0,
    int DecodedAudioBlocks = 0,
    int PlayedAudioBuffers = 0,
    int LostAudioBuffers = 0,
    int DisplayedPictures = 0);

public interface ILibVlcPlayerProvider
{
    LibVLCSharp.Shared.MediaPlayer NativeMediaPlayer { get; }
}

public interface IMediaPlaybackEngine : IAsyncDisposable
{
    PlaybackState State { get; }
    MediaItem? CurrentMedia { get; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    double PlaybackSpeed { get; }
    double Volume { get; }
    bool IsMuted { get; }
    TimeSpan AudioDelay { get; }
    TimeSpan SubtitleDelay { get; }
    ABRepeatRange? ABRepeat { get; }
    int CurrentChapter { get; }
    bool UseHardwareDecoding { get; set; }
    string HardwareDecoderProfile { get; set; }
    string AudioOutputEngine { get; set; }
    string CinemaAudioMode { get; set; }
    int FileCachingMs { get; set; }
    int NetworkCachingMs { get; set; }
    bool UseRtspOverTcp { get; set; }
    bool IsNativeSubtitleRenderer { get; }

    Task OpenAsync(MediaItem item, CancellationToken cancellationToken = default);
    Task PlayAsync(CancellationToken cancellationToken = default);
    Task PauseAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);
    void StepFrame();
    void SetPlaybackSpeed(double speed);
    void SetVolume(double volume);
    void SetMuted(bool muted);
    void SetAudioDelay(TimeSpan delay);
    void SetSubtitleDelay(TimeSpan delay);
    void SetAudioChannelMode(AudioChannelMode mode);
    IReadOnlyList<AudioDeviceInfo> GetAudioOutputDevices();
    void SetAudioOutputDevice(string deviceId);
    bool TrySetABRepeat(TimeSpan pointA, TimeSpan pointB);
    void ClearABRepeat();
    void ApplyEqualizer(EqualizerPreset? preset);
    void SetAspectRatio(AspectRatioMode aspectRatio);
    void SetCropMode(VideoCropMode crop);
    void SetVideoScale(VideoScaleMode scale);
    void SetDeinterlace(bool enabled);
    void SetDeinterlaceMode(DeinterlaceAlgorithm mode);
    void SetVideoAdjustments(VideoAdjustOptions options);
    bool TakeSnapshot(string outputFilePath);
    IReadOnlyList<AudioTrackInfo> GetAudioTracks();
    void SetAudioTrack(int trackId);
    IReadOnlyList<VideoTrackInfo> GetVideoTracks();
    void SetVideoTrack(int trackId);
    IReadOnlyList<SubtitleTrackInfo> GetSubtitleTracks();
    void SetSubtitleTrack(int trackId);
    bool AddSubtitleFile(string filePath);
    IReadOnlyList<TitleInfo> GetTitles();
    void SetTitle(int index);
    IReadOnlyList<ChapterInfo> GetChapters();
    void SetChapter(int index);
    void NextChapter();
    void PreviousChapter();
    Task<IReadOnlyList<RendererDeviceInfo>> DiscoverRenderersAsync(CancellationToken cancellationToken = default);
    bool SetRenderer(string? rendererName);
    LiveMediaTelemetry GetLiveTelemetry();

    VideoTransformMode VideoTransform { get; set; }
    bool InvertColors { get; set; }
    bool SepiaFilter { get; set; }
    bool MirrorFilter { get; set; }
    bool AudioNormalize { get; set; }
    bool AudioKaraoke { get; set; }
    AudioVisualizationMode AudioVisualization { get; set; }
    float SharpenSigma { get; set; }
    float BlurSigma { get; set; }
    VideoStylizeEffect StylizeEffect { get; set; }
    AudioCompressorOptions AudioCompressor { get; set; }
    AudioSpatializerOptions AudioSpatializer { get; set; }
    bool StereoWidenerEnabled { get; set; }
    bool MarqueeEnabled { get; set; }
    string MarqueeText { get; set; }
    bool WatermarkEnabled { get; set; }
    string WatermarkFilePath { get; set; }
    int WatermarkOpacity { get; set; }
    Viewpoint360Options ActiveViewpoint { get; }
    void SetViewpoint(Viewpoint360Options viewpoint);
    void NavigateDiscMenu(int navigationMode);
    bool SaveMediaMetadata(string title, string artist, string album, string genre);
    IReadOnlyList<ServiceDiscoveryCategoryInfo> GetAvailableServiceDiscoveries();
    Task<IReadOnlyList<DiscoveredServiceMedia>> DiscoverServicesAsync(string serviceName, CancellationToken cancellationToken = default);
    Task ReloadWithUpdatedFiltersAsync(CancellationToken cancellationToken = default);
}

public sealed class PlaybackCoordinator : IMediaPlaybackEngine
{
    private readonly IMediaEventBus _eventBus;

    public PlaybackCoordinator(IMediaEventBus eventBus)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        _eventBus = eventBus;
    }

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
    public int CurrentChapter { get; private set; } = -1;
    public bool UseHardwareDecoding { get; set; } = true;
    public string HardwareDecoderProfile { get; set; } = "Auto (D3D11VA)";
    public string AudioOutputEngine { get; set; } = "Auto";
    public string CinemaAudioMode { get; set; } = LibVlcDecoderOptionMapper.DefaultCinemaAudioMode;
    public int FileCachingMs { get; set; } = LibVlcDecoderOptionMapper.DefaultLocalFileCachingMs;
    public int NetworkCachingMs { get; set; } = 1000;
    public bool UseRtspOverTcp { get; set; }
    public bool IsNativeSubtitleRenderer => false;

    public AspectRatioMode CurrentAspectRatio { get; private set; } = AspectRatioMode.Default;
    public VideoCropMode CurrentCropMode { get; private set; } = VideoCropMode.Default;
    public VideoScaleMode CurrentScaleMode { get; private set; } = VideoScaleMode.FitWindow;
    public bool IsDeinterlaceEnabled { get; private set; }
    public DeinterlaceAlgorithm CurrentDeinterlaceMode { get; private set; } = DeinterlaceAlgorithm.Off;
    public VideoAdjustOptions CurrentAdjustments { get; private set; } = new();
    public EqualizerPreset? CurrentEqualizer { get; private set; }
    public AudioChannelMode CurrentChannelMode { get; private set; } = AudioChannelMode.Stereo;
    public string? SelectedAudioDeviceId { get; private set; }
    public string? SelectedRendererName { get; private set; }
    public int SelectedAudioTrackId { get; private set; } = -1;
    public int SelectedVideoTrackId { get; private set; } = -1;
    public int SelectedSubtitleTrackId { get; private set; } = -1;
    public int CurrentTitle { get; private set; } = -1;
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
    public int LastNavigationMode { get; private set; } = -1;

    public void SetViewpoint(Viewpoint360Options viewpoint)
    {
        ArgumentNullException.ThrowIfNull(viewpoint);
        ActiveViewpoint = viewpoint.Normalize();
    }

    public void NavigateDiscMenu(int navigationMode) => LastNavigationMode = navigationMode;

    public bool SaveMediaMetadata(string title, string artist, string album, string genre)
    {
        if (CurrentMedia is null)
        {
            return false;
        }

        var currentMeta = CurrentMedia.Metadata ?? new MediaMetadata();
        CurrentMedia = CurrentMedia with
        {
            DisplayName = string.IsNullOrWhiteSpace(title) ? CurrentMedia.DisplayName : title.Trim(),
            Metadata = currentMeta with
            {
                Title = string.IsNullOrWhiteSpace(title) ? currentMeta.Title : title.Trim(),
                Artist = string.IsNullOrWhiteSpace(artist) ? currentMeta.Artist : artist.Trim(),
                Album = string.IsNullOrWhiteSpace(album) ? currentMeta.Album : album.Trim(),
            },
        };
        return true;
    }

    public IReadOnlyList<ServiceDiscoveryCategoryInfo> GetAvailableServiceDiscoveries() =>
    [
        new ServiceDiscoveryCategoryInfo("upnp", "Universal Plug'n'Play (UPnP / DLNA)", "Lan"),
        new ServiceDiscoveryCategoryInfo("sap", "Network Streams (SAP)", "Lan"),
        new ServiceDiscoveryCategoryInfo("podcast", "Podcasts", "Podcasts"),
        new ServiceDiscoveryCategoryInfo("mediadirs", "Local Media Folders", "Localdirs"),
    ];

    public Task<IReadOnlyList<DiscoveredServiceMedia>> DiscoverServicesAsync(string serviceName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<DiscoveredServiceMedia>>(Array.Empty<DiscoveredServiceMedia>());
    }

    public Task ReloadWithUpdatedFiltersAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task OpenAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();

        CurrentMedia = item;
        Duration = item.Duration;
        Position = TimeSpan.Zero;
        ABRepeat = null;
        CurrentChapter = item.Duration > TimeSpan.Zero ? 0 : -1;
        TransitionTo(PlaybackState.Opening);
        TransitionTo(PlaybackState.Playing);
        return Task.CompletedTask;
    }

    public Task PlayAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentMedia is null)
        {
            return Task.CompletedTask;
        }

        if (State is PlaybackState.Paused or PlaybackState.Stopped or PlaybackState.Completed)
        {
            if (State == PlaybackState.Completed)
            {
                Position = TimeSpan.Zero;
            }

            TransitionTo(PlaybackState.Playing);
        }

        return Task.CompletedTask;
    }

    public Task PauseAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (State == PlaybackState.Playing)
        {
            TransitionTo(PlaybackState.Paused);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Position = TimeSpan.Zero;
        ABRepeat = null;
        TransitionTo(PlaybackState.Stopped);
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentMedia is null)
        {
            return Task.CompletedTask;
        }

        var clamped = position < TimeSpan.Zero
            ? TimeSpan.Zero
            : (Duration > TimeSpan.Zero && position > Duration ? Duration : position);
        Position = clamped;
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
        return Task.CompletedTask;
    }

    public void StepFrame()
    {
        if (CurrentMedia is null || State == PlaybackState.Completed)
        {
            return;
        }

        if (State == PlaybackState.Playing)
        {
            TransitionTo(PlaybackState.Paused);
        }

        var next = Position + TimeSpan.FromMilliseconds(33);
        Position = Duration > TimeSpan.Zero && next > Duration ? Duration : next;
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));

        if (Duration > TimeSpan.Zero && Position >= Duration)
        {
            TransitionTo(PlaybackState.Completed);
        }
    }

    public void AdvancePosition(TimeSpan newPosition)
    {
        if (State != PlaybackState.Playing || CurrentMedia is null)
        {
            return;
        }

        if (ABRepeat is { IsValid: true } ab && newPosition >= ab.PointB)
        {
            Position = ab.PointA;
            _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
            return;
        }

        if (Duration > TimeSpan.Zero && newPosition >= Duration)
        {
            Position = Duration;
            _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
            TransitionTo(PlaybackState.Completed);
            return;
        }

        Position = newPosition < TimeSpan.Zero ? TimeSpan.Zero : newPosition;
        _eventBus.Publish(new PlaybackPositionChangedEvent(Position, Duration));
    }

    public void SetPlaybackSpeed(double speed) => PlaybackSpeed = Math.Clamp(speed, 0.25, 4.0);
    public void SetVolume(double volume) => Volume = Math.Clamp(volume, AudioLevels.MinVolume, AudioLevels.MaxVolume);
    public void SetMuted(bool muted) => IsMuted = muted;
    public void SetAudioDelay(TimeSpan delay) => AudioDelay = delay;
    public void SetSubtitleDelay(TimeSpan delay) => SubtitleDelay = delay;
    public void SetAudioChannelMode(AudioChannelMode mode) => CurrentChannelMode = mode;

    public IReadOnlyList<AudioDeviceInfo> GetAudioOutputDevices() =>
        [new AudioDeviceInfo("default", "System Default (WASAPI)", true, 2)];

    public void SetAudioOutputDevice(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        SelectedAudioDeviceId = deviceId;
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

    public void ApplyEqualizer(EqualizerPreset? preset) => CurrentEqualizer = preset;
    public void SetAspectRatio(AspectRatioMode aspectRatio) => CurrentAspectRatio = aspectRatio;
    public void SetCropMode(VideoCropMode crop) => CurrentCropMode = crop;
    public void SetVideoScale(VideoScaleMode scale) => CurrentScaleMode = scale;
    public void SetDeinterlace(bool enabled) => SetDeinterlaceMode(enabled ? DeinterlaceAlgorithm.Yadif : DeinterlaceAlgorithm.Off);

    public void SetDeinterlaceMode(DeinterlaceAlgorithm mode)
    {
        CurrentDeinterlaceMode = mode;
        IsDeinterlaceEnabled = mode != DeinterlaceAlgorithm.Off;
    }

    public void SetVideoAdjustments(VideoAdjustOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CurrentAdjustments = options.Normalize();
    }

    public bool TakeSnapshot(string outputFilePath) => !string.IsNullOrWhiteSpace(outputFilePath) && CurrentMedia is not null;

    public IReadOnlyList<AudioTrackInfo> GetAudioTracks() =>
        CurrentMedia is null ? Array.Empty<AudioTrackInfo>() : [new AudioTrackInfo(1, "und", "Default Audio", 2, 48000)];

    public void SetAudioTrack(int trackId) => SelectedAudioTrackId = trackId;

    public IReadOnlyList<VideoTrackInfo> GetVideoTracks() =>
        CurrentMedia is null ? Array.Empty<VideoTrackInfo>() : [new VideoTrackInfo(1, "Video Track 1")];

    public void SetVideoTrack(int trackId) => SelectedVideoTrackId = trackId;

    public IReadOnlyList<SubtitleTrackInfo> GetSubtitleTracks() =>
        CurrentMedia is null ? Array.Empty<SubtitleTrackInfo>() : [new SubtitleTrackInfo(-1, "none", "Disabled", false)];

    public void SetSubtitleTrack(int trackId) => SelectedSubtitleTrackId = trackId;

    public bool AddSubtitleFile(string filePath) => !string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath);

    public IReadOnlyList<TitleInfo> GetTitles() =>
        CurrentMedia is null ? Array.Empty<TitleInfo>() : [new TitleInfo(0, "Title 1", Duration)];

    public void SetTitle(int index)
    {
        if (index >= 0 && index < AvailableTitleCount)
        {
            CurrentTitle = index;
        }
    }

    public IReadOnlyList<ChapterInfo> GetChapters()
    {
        if (CurrentMedia is null)
        {
            return Array.Empty<ChapterInfo>();
        }

        if (CurrentMedia.Chapters is { Count: > 0 } chapters)
        {
            return chapters
                .Select(chapter => new ChapterInfo(
                    chapter.Index,
                    string.IsNullOrWhiteSpace(chapter.Title) ? $"Chapter {chapter.Index + 1}" : chapter.Title,
                    chapter.Start,
                    chapter.End > chapter.Start ? chapter.End - chapter.Start : TimeSpan.Zero))
                .ToArray();
        }

        return [new ChapterInfo(0, "Chapter 1", TimeSpan.Zero, Duration)];
    }

    public void SetChapter(int index)
    {
        if (index >= 0 && index < AvailableChapterCount)
        {
            CurrentChapter = index;
        }
    }

    public void NextChapter()
    {
        if (AvailableChapterCount == 0)
        {
            return;
        }

        CurrentChapter = Math.Min(CurrentChapter + 1, AvailableChapterCount - 1);
    }

    public void PreviousChapter()
    {
        if (AvailableChapterCount == 0 || CurrentChapter <= 0)
        {
            return;
        }

        CurrentChapter = Math.Max(0, CurrentChapter - 1);
    }

    private int AvailableChapterCount => CurrentMedia?.Chapters is { Count: > 0 } chapters
        ? chapters.Count
        : CurrentMedia is null ? 0 : 1;

    private int AvailableTitleCount => CurrentMedia is null ? 0 : 1;

    public Task<IReadOnlyList<RendererDeviceInfo>> DiscoverRenderersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<RendererDeviceInfo>>(Array.Empty<RendererDeviceInfo>());
    }

    public bool SetRenderer(string? rendererName)
    {
        SelectedRendererName = rendererName;
        return true;
    }

    public LiveMediaTelemetry GetLiveTelemetry()
    {
        var meta = CurrentMedia?.Metadata;
        return new LiveMediaTelemetry(
            meta?.VideoCodec,
            meta?.Width ?? 0,
            meta?.Height ?? 0,
            0,
            meta?.AudioCodec,
            2,
            48000,
            0,
            0,
            0,
            0);
    }

    public static bool ShouldSaveResumePosition(TimeSpan position, TimeSpan duration) =>
        duration > TimeSpan.FromSeconds(20) &&
        position > TimeSpan.FromSeconds(10) &&
        position < TimeSpan.FromTicks((long)(duration.Ticks * 0.95));

    public ValueTask DisposeAsync()
    {
        ABRepeat = null;
        CurrentMedia = null;
        State = PlaybackState.Stopped;
        return ValueTask.CompletedTask;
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
}
