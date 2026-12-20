using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.AudioEngine;
using FrogPlayer.Core.Events;
using FrogPlayer.Core.Results;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.Metadata;
using FrogPlayer.VideoEngine;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class VideoControlsViewModel : ObservableObject, IDisposable
{
    private readonly IMediaPlaybackEngine _engine;
    private readonly IVideoRenderer _videoPolicy;
    private readonly IMetadataExtractor? _metadataExtractor;
    private readonly ITimelineThumbnailService? _timelineThumbnailService;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDisposable _stateSub;
    private readonly IDisposable _logSub;
    private CancellationTokenSource? _seekPreviewCancellation;

    private TimeSpan? _pointA;
    private bool _suppressAudioDeviceApply;
    private CancellationTokenSource? _filterReloadCts;
    private readonly List<EngineLogMessageEvent> _rawLogs = [];

    [ObservableProperty]
    private AspectRatioMode _selectedAspectRatio = AspectRatioMode.Default;

    [ObservableProperty]
    private VideoCropMode _selectedCropMode = VideoCropMode.Default;

    [ObservableProperty]
    private VideoScaleMode _selectedScaleMode = VideoScaleMode.FitWindow;

    [ObservableProperty]
    private bool _isDeinterlaceEnabled;

    [ObservableProperty]
    private DeinterlaceAlgorithm _selectedDeinterlaceMode = DeinterlaceAlgorithm.Off;

    [ObservableProperty]
    private VideoTransformMode _selectedVideoTransform = VideoTransformMode.None;

    [ObservableProperty]
    private bool _isInvertEnabled;

    [ObservableProperty]
    private bool _isSepiaEnabled;

    [ObservableProperty]
    private bool _isMirrorEnabled;

    [ObservableProperty]
    private bool _isNormalizeEnabled;

    [ObservableProperty]
    private bool _isKaraokeEnabled;

    [ObservableProperty]
    private AudioVisualizationMode _selectedVisualization = AudioVisualizationMode.Off;

    [ObservableProperty]
    private float _sharpenSigma;

    [ObservableProperty]
    private float _blurSigma;

    [ObservableProperty]
    private VideoStylizeEffect _selectedStylizeEffect = VideoStylizeEffect.None;

    [ObservableProperty]
    private bool _isCompressorEnabled;

    [ObservableProperty]
    private float _compressorThresholdDb = -18.0f;

    [ObservableProperty]
    private float _compressorRatio = 4.0f;

    [ObservableProperty]
    private float _compressorMakeupGainDb = 4.0f;

    [ObservableProperty]
    private bool _isSpatializerEnabled;

    [ObservableProperty]
    private float _spatializerRoomSize = 0.85f;

    [ObservableProperty]
    private float _spatializerWidth = 2.0f;

    [ObservableProperty]
    private bool _isStereoWidenerEnabled;

    [ObservableProperty]
    private bool _isMarqueeEnabled;

    [ObservableProperty]
    private string _marqueeText = "Frog Player";

    [ObservableProperty]
    private bool _isWatermarkEnabled;

    [ObservableProperty]
    private string _watermarkFilePath = string.Empty;

    [ObservableProperty]
    private int _watermarkOpacity = 200;

    [ObservableProperty]
    private float _viewpointYaw;

    [ObservableProperty]
    private float _viewpointPitch;

    [ObservableProperty]
    private float _viewpointRoll;

    [ObservableProperty]
    private float _viewpointFov = 80.0f;

    [ObservableProperty]
    private string _metadataSaveStatus = string.Empty;

    [ObservableProperty]
    private string _logSeverityFilter = "All";

    [ObservableProperty]
    private string _logSearchQuery = string.Empty;

    public IReadOnlyList<string> LogSeverityLevels { get; } = ["All", "Error", "Warning", "Notice", "Debug"];
    public ObservableCollection<string> FilteredLogMessages { get; } = [];

    [ObservableProperty]
    private bool _isAdjustEnabled;

    [ObservableProperty]
    private float _contrast = 1.0f;

    [ObservableProperty]
    private float _brightness = 1.0f;

    [ObservableProperty]
    private float _hue;

    [ObservableProperty]
    private float _saturation = 1.0f;

    [ObservableProperty]
    private float _gamma = 1.0f;

    [ObservableProperty]
    private string _abLoopStatus = "A-B Loop: Off";

    [ObservableProperty]
    private string _snapshotStatus = string.Empty;

    [ObservableProperty]
    private BitmapImage? _seekPreviewImage;

    [ObservableProperty]
    private bool _isSeekPreviewImageVisible;

    [ObservableProperty]
    private string _seekPreviewTimeText = "00:00";

    [ObservableProperty]
    private string _seekPreviewErrorText = string.Empty;

    [ObservableProperty]
    private AudioTrackInfo? _selectedAudioTrack;

    [ObservableProperty]
    private VideoTrackInfo? _selectedVideoTrack;

    [ObservableProperty]
    private SubtitleTrackInfo? _selectedSubtitleTrack;

    [ObservableProperty]
    private TitleInfo? _selectedTitle;

    [ObservableProperty]
    private ChapterInfo? _selectedChapter;

    [ObservableProperty]
    private AudioDeviceInfo? _selectedAudioDevice;

    [ObservableProperty]
    private AudioChannelMode _selectedAudioChannelMode = AudioChannelMode.Stereo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedAudioDelay))]
    private TimeSpan _audioDelay = TimeSpan.Zero;

    [ObservableProperty]
    private RendererDeviceInfo? _selectedRenderer;

    [ObservableProperty]
    private string _rendererStatus = "Local playback (this PC)";

    [ObservableProperty]
    private string _mediaInfoReport = "Open a media file or stream to inspect codec & stream telemetry.";

    [ObservableProperty]
    private string _bookmarkStatus = "No bookmarks for current media.";

    [ObservableProperty]
    private string _infoTitle = "—";

    [ObservableProperty]
    private string _infoArtist = "—";

    [ObservableProperty]
    private string _infoAlbum = "—";

    [ObservableProperty]
    private string _infoGenre = "—";

    [ObservableProperty]
    private string _infoDuration = "00:00";

    [ObservableProperty]
    private string _infoSource = "—";

    [ObservableProperty]
    private string _infoCodecDetails = "Open a media file or stream to view decoded stream details.";

    [ObservableProperty]
    private string _statsReadKb = "0.0 KB";

    [ObservableProperty]
    private string _statsDemuxBitrate = "0.0 kbps";

    [ObservableProperty]
    private string _statsInputBitrate = "0.0 kbps";

    [ObservableProperty]
    private int _statsDecodedVideo;

    [ObservableProperty]
    private int _statsDisplayedPictures;

    [ObservableProperty]
    private int _statsLostPictures;

    [ObservableProperty]
    private int _statsDecodedAudio;

    [ObservableProperty]
    private int _statsPlayedAudioBuffers;

    [ObservableProperty]
    private int _statsLostAudioBuffers;

    public ObservableCollection<AudioTrackInfo> AudioTracks { get; } = [];
    public ObservableCollection<VideoTrackInfo> VideoTracks { get; } = [];
    public ObservableCollection<SubtitleTrackInfo> SubtitleTracks { get; } = [];
    public ObservableCollection<TitleInfo> Titles { get; } = [];
    public ObservableCollection<ChapterInfo> Chapters { get; } = [];
    public ObservableCollection<AudioDeviceInfo> AudioDevices { get; } = [];
    public ObservableCollection<RendererDeviceInfo> Renderers { get; } = [];
    public ObservableCollection<BookmarkEntry> Bookmarks { get; } = [];
    public ObservableCollection<string> LogMessages { get; } = [];

    public IReadOnlyList<AspectRatioMode> AspectRatios { get; } = Enum.GetValues<AspectRatioMode>();
    public IReadOnlyList<VideoCropMode> CropModes { get; } = Enum.GetValues<VideoCropMode>();
    public IReadOnlyList<VideoScaleMode> ScaleModes { get; } = Enum.GetValues<VideoScaleMode>();
    public IReadOnlyList<DeinterlaceAlgorithm> DeinterlaceModes { get; } = Enum.GetValues<DeinterlaceAlgorithm>();
    public IReadOnlyList<VideoTransformMode> VideoTransforms { get; } = Enum.GetValues<VideoTransformMode>();
    public IReadOnlyList<VideoStylizeEffect> StylizeEffects { get; } = Enum.GetValues<VideoStylizeEffect>();
    public IReadOnlyList<AudioVisualizationMode> VisualizationModes { get; } = Enum.GetValues<AudioVisualizationMode>();
    public IReadOnlyList<AudioChannelMode> AudioChannelModes { get; } = Enum.GetValues<AudioChannelMode>();

    public string FormattedAudioDelay => string.Create(
        CultureInfo.InvariantCulture,
        $"{(AudioDelay >= TimeSpan.Zero ? "+" : string.Empty)}{(int)Math.Round(AudioDelay.TotalMilliseconds)} ms");

    public VideoControlsViewModel(
        IMediaPlaybackEngine engine,
        IVideoRenderer videoPolicy,
        IMediaEventBus eventBus,
        IUiDispatcher dispatcher,
        IMetadataExtractor? metadataExtractor = null,
        ITimelineThumbnailService? timelineThumbnailService = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(videoPolicy);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _engine = engine;
        _videoPolicy = videoPolicy;
        _metadataExtractor = metadataExtractor;
        _timelineThumbnailService = timelineThumbnailService;
        _dispatcher = dispatcher;
        _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnPlaybackStateChanged);
        _logSub = eventBus.Subscribe<EngineLogMessageEvent>(OnEngineLogMessage);
        RefreshAudioDevices();
    }

    public void RequestTimelinePreview(TimeSpan position, bool loadImage = true)
    {
        SeekPreviewTimeText = FormatTimelinePosition(position);
        SeekPreviewImage = null;
        IsSeekPreviewImageVisible = false;
        SeekPreviewErrorText = string.Empty;

        var media = _engine.CurrentMedia;
        if (!loadImage || _timelineThumbnailService is null || media is null || media.MediaType == MediaType.Stream)
        {
            CancelTimelinePreviewRequest();
            return;
        }

        var cancellation = new CancellationTokenSource();
        Interlocked.Exchange(ref _seekPreviewCancellation, cancellation)?.Cancel();
        _ = LoadTimelinePreviewAsync(media.SourceUri, position, cancellation);
    }

    public void CancelTimelinePreview()
    {
        CancelTimelinePreviewRequest();
        SeekPreviewImage = null;
        IsSeekPreviewImageVisible = false;
        SeekPreviewErrorText = string.Empty;
    }

    [RelayCommand]
    private void SetPointA()
    {
        _pointA = _engine.Position;
        AbLoopStatus = $"A: {TimecodeFormatter.Format(_pointA.Value)} (Set B)";
    }

    [RelayCommand]
    private void SetPointB()
    {
        var a = _pointA ?? TimeSpan.Zero;
        var b = _engine.Position;
        if (_engine.TrySetABRepeat(a, b))
        {
            AbLoopStatus = $"A-B: {TimecodeFormatter.Format(a)} -> {TimecodeFormatter.Format(b)}";
        }
        else
        {
            AbLoopStatus = "Point B must be >200ms after A";
        }
    }

    [RelayCommand]
    private void ClearABLoop()
    {
        _pointA = null;
        _engine.ClearABRepeat();
        AbLoopStatus = "A-B Loop: Off";
    }

    [RelayCommand]
    private void StepFrame() => _engine.StepFrame();

    [RelayCommand]
    private void CycleAspectRatio() => SelectedAspectRatio = CycleValue(AspectRatios, SelectedAspectRatio);

    [RelayCommand]
    private void CycleCropMode() => SelectedCropMode = CycleValue(CropModes, SelectedCropMode);

    [RelayCommand]
    private void CycleScaleMode() => SelectedScaleMode = CycleValue(ScaleModes, SelectedScaleMode);

    [RelayCommand]
    private void CycleDeinterlaceMode() => SelectedDeinterlaceMode = CycleValue(DeinterlaceModes, SelectedDeinterlaceMode);

    [RelayCommand]
    private void ToggleDeinterlace() => IsDeinterlaceEnabled = !IsDeinterlaceEnabled;

    [RelayCommand]
    private void CycleAudioTrack()
    {
        if (AudioTracks.Count == 0)
        {
            RefreshTracks();
        }

        if (AudioTracks.Count > 0)
        {
            SelectedAudioTrack = CycleById(AudioTracks, SelectedAudioTrack, static t => t.Id);
        }
    }

    [RelayCommand]
    private void CycleSubtitleTrack()
    {
        if (SubtitleTracks.Count == 0)
        {
            RefreshTracks();
        }

        if (SubtitleTracks.Count > 0)
        {
            SelectedSubtitleTrack = CycleById(SubtitleTracks, SelectedSubtitleTrack, static t => t.Id);
        }
    }

    [RelayCommand]
    private void CycleAudioDevice()
    {
        if (AudioDevices.Count == 0)
        {
            RefreshAudioDevices();
        }

        if (AudioDevices.Count > 0)
        {
            SelectedAudioDevice = CycleById(AudioDevices, SelectedAudioDevice, static d => d.Id);
        }
    }

    private static T CycleValue<T>(IReadOnlyList<T> items, T current) where T : struct, Enum
    {
        if (items.Count == 0)
        {
            return current;
        }

        var idx = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], current))
            {
                idx = i;
                break;
            }
        }

        return items[(idx + 1) % items.Count];
    }

    private static T CycleById<T, TId>(IReadOnlyList<T> items, T? current, Func<T, TId> idSelector)
        where T : class
        where TId : notnull
    {
        if (current is null)
        {
            return items[0];
        }

        var currentId = idSelector(current);
        var idx = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<TId>.Default.Equals(idSelector(items[i]), currentId))
            {
                idx = i;
                break;
            }
        }

        return items[(idx + 1) % items.Count];
    }

    [RelayCommand]
    private void PreviousChapter() => _engine.PreviousChapter();

    [RelayCommand]
    private void NextChapter() => _engine.NextChapter();

    [RelayCommand]
    private void ResetAdjustments()
    {
        IsAdjustEnabled = false;
        Contrast = 1.0f;
        Brightness = 1.0f;
        Hue = 0.0f;
        Saturation = 1.0f;
        Gamma = 1.0f;
        ApplyVideoAdjustments();
    }

    [RelayCommand]
    private void NudgeAudioDelay(double deltaMilliseconds)
    {
        var next = AudioDelay + TimeSpan.FromMilliseconds(deltaMilliseconds);
        AudioDelay = TimeSpan.FromMilliseconds(Math.Clamp(next.TotalMilliseconds, -10000, 10000));
    }

    [RelayCommand]
    private void ResetAudioDelay() => AudioDelay = TimeSpan.Zero;

    [RelayCommand]
    private void RefreshAudioDevices()
    {
        var devices = _engine.GetAudioOutputDevices();
        _dispatcher.Invoke(() =>
        {
            _suppressAudioDeviceApply = true;
            try
            {
                AudioDevices.Clear();
                foreach (var d in devices)
                {
                    AudioDevices.Add(d);
                }

                SelectedAudioDevice = AudioDevices.FirstOrDefault(static d => d.IsDefault)
                    ?? AudioDevices.FirstOrDefault();
            }
            finally
            {
                _suppressAudioDeviceApply = false;
            }
        });
    }

    [RelayCommand]
    private async Task DiscoverRenderersAsync(CancellationToken cancellationToken)
    {
        _dispatcher.Invoke(() => RendererStatus = "Scanning LAN for Chromecast / DLNA renderers...");
        var found = await _engine.DiscoverRenderersAsync(cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() =>
        {
            Renderers.Clear();
            foreach (var r in found)
            {
                Renderers.Add(r);
            }

            RendererStatus = found.Count > 0
                ? $"Found {found.Count} cast renderer(s)."
                : "No Chromecast/DLNA renderers found on local network.";
        });
    }

    [RelayCommand]
    private void ClearRenderer()
    {
        SelectedRenderer = null;
        _engine.SetRenderer(null);
        RendererStatus = "Local playback (this PC)";
    }

    [RelayCommand]
    private void CaptureSnapshot()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var folder = string.IsNullOrWhiteSpace(pictures) ? Path.GetTempPath() : Path.Combine(pictures, "FrogPlayer");
        var fileName = $"FrogSnapshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
        var path = Path.Combine(folder, fileName);

        SnapshotStatus = _engine.TakeSnapshot(path)
            ? $"Saved snapshot: {fileName}"
            : "Start playback to capture a frame snapshot.";
    }

    [RelayCommand]
    private async Task ExportContactSheetAsync(CancellationToken cancellationToken)
    {
        var media = _engine.CurrentMedia;
        if (media is null)
        {
            SnapshotStatus = "Open a local video before generating a thumbnail contact sheet.";
            return;
        }

        if (_timelineThumbnailService is null)
        {
            SnapshotStatus = "FFmpeg thumbnail service unavailable.";
            return;
        }

        if (!Uri.TryCreate(media.SourceUri, UriKind.Absolute, out var uri) || !uri.IsFile || !File.Exists(media.SourceUri))
        {
            SnapshotStatus = "Contact sheets require a local video file.";
            return;
        }

        SnapshotStatus = "Generating 4x4 thumbnail contact sheet...";
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var folder = string.IsNullOrWhiteSpace(pictures) ? Path.GetTempPath() : Path.Combine(pictures, "FrogPlayer");
        var fileName = $"FrogSheet_{DateTime.Now:yyyyMMdd_HHmmss}.png";
        var outputPath = Path.Combine(folder, fileName);
        var duration = _engine.Duration > TimeSpan.Zero ? _engine.Duration : media.Duration;

        var result = await _timelineThumbnailService
            .GenerateThumbnailContactSheetAsync(media.SourceUri, outputPath, duration, cancellationToken)
            .ConfigureAwait(false);

        _dispatcher.Invoke(() =>
        {
            SnapshotStatus = result.IsSuccess
                ? $"Saved contact sheet: {fileName}"
                : $"Contact sheet failed: {result.Error.Message}";
        });
    }

    [RelayCommand]
    private void RefreshTracks()
    {
        var audio = _engine.GetAudioTracks();
        var video = _engine.GetVideoTracks();
        var subs = _engine.GetSubtitleTracks();
        var titles = _engine.GetTitles();
        var chapters = _engine.GetChapters();
        _dispatcher.Invoke(() =>
        {
            AudioTracks.Clear();
            foreach (var a in audio)
            {
                AudioTracks.Add(a);
            }

            VideoTracks.Clear();
            foreach (var v in video)
            {
                VideoTracks.Add(v);
            }

            SubtitleTracks.Clear();
            foreach (var s in subs)
            {
                SubtitleTracks.Add(s);
            }

            Titles.Clear();
            foreach (var t in titles)
            {
                Titles.Add(t);
            }

            Chapters.Clear();
            foreach (var c in chapters)
            {
                Chapters.Add(c);
            }
        });
    }

    [RelayCommand]
    private void AddBookmark()
    {
        if (_engine.CurrentMedia is null)
        {
            return;
        }

        var pos = _engine.Position;
        var label = $"{_engine.CurrentMedia.DisplayName} @ {TimecodeFormatter.Format(pos)}";
        Bookmarks.Add(new BookmarkEntry(Guid.NewGuid(), _engine.CurrentMedia.SourceUri, label, pos));
        BookmarkStatus = $"Saved bookmark at {TimecodeFormatter.Format(pos)}";
    }

    [RelayCommand]
    private async Task JumpToBookmarkAsync(BookmarkEntry? bookmark, CancellationToken cancellationToken)
    {
        if (bookmark is null)
        {
            return;
        }

        if (_engine.CurrentMedia is null ||
            !string.Equals(_engine.CurrentMedia.SourceUri, bookmark.SourceUri, StringComparison.OrdinalIgnoreCase))
        {
            var media = MediaItem.FromPath(bookmark.SourceUri, MediaFileExtensions.ClassifyExtension(bookmark.SourceUri));
            await _engine.OpenAsync(media, cancellationToken).ConfigureAwait(false);
        }

        await _engine.SeekAsync(bookmark.Position, cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private void ClearBookmarks()
    {
        Bookmarks.Clear();
        BookmarkStatus = "Bookmarks cleared.";
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _rawLogs.Clear();
        LogMessages.Clear();
        FilteredLogMessages.Clear();
    }

    public bool ExportLogsToFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllLines(filePath, FilteredLogMessages.Count > 0 ? FilteredLogMessages : LogMessages);
        return true;
    }

    partial void OnLogSeverityFilterChanged(string value) => RebuildFilteredLogs();
    partial void OnLogSearchQueryChanged(string value) => RebuildFilteredLogs();

    private void RebuildFilteredLogs()
    {
        var list = new List<string>(_rawLogs.Count);
        foreach (var entry in _rawLogs)
        {
            if (MatchesLogFilter(entry))
            {
                list.Add(FormatLogLine(entry));
            }
        }

        _dispatcher.Invoke(() =>
        {
            FilteredLogMessages.Clear();
            foreach (var l in list)
            {
                FilteredLogMessages.Add(l);
            }
        });
    }

    private bool MatchesLogFilter(EngineLogMessageEvent evt)
    {
        if (!string.Equals(LogSeverityFilter, "All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(evt.Level, LogSeverityFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(LogSearchQuery))
        {
            var q = LogSearchQuery.Trim();
            return evt.Message.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   evt.Module.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   evt.Level.Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private static string FormatLogLine(EngineLogMessageEvent evt) =>
        $"[{evt.TimestampUtc:HH:mm:ss}] [{evt.Level}] {evt.Module}: {evt.Message}";

    [RelayCommand]
    private void NavigateDiscMenu(object? rawMode)
    {
        if (rawMode is int intMode)
        {
            _engine.NavigateDiscMenu(intMode);
        }
        else if (rawMode is string strMode && int.TryParse(strMode, CultureInfo.InvariantCulture, out var parsed))
        {
            _engine.NavigateDiscMenu(parsed);
        }
    }

    [RelayCommand]
    private void ResetViewpoint()
    {
        ViewpointYaw = 0.0f;
        ViewpointPitch = 0.0f;
        ViewpointRoll = 0.0f;
        ViewpointFov = 80.0f;
        ApplyViewpoint();
    }

    [RelayCommand]
    private void SaveMetadata()
    {
        var saved = _engine.SaveMediaMetadata(InfoTitle, InfoArtist, InfoAlbum, InfoGenre);
        MetadataSaveStatus = saved
            ? $"Metadata saved at {DateTime.Now:HH:mm:ss}."
            : "Load a local media file to save embedded metadata.";
    }

    [RelayCommand]
    private void ApplyMarqueeAndWatermark()
    {
        _engine.MarqueeEnabled = IsMarqueeEnabled;
        _engine.MarqueeText = MarqueeText;
        _engine.WatermarkEnabled = IsWatermarkEnabled;
        _engine.WatermarkFilePath = WatermarkFilePath;
        _engine.WatermarkOpacity = WatermarkOpacity;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    [RelayCommand]
    public async Task<string> InspectMediaInfoAsync(CancellationToken cancellationToken = default)
    {
        var media = _engine.CurrentMedia;
        if (media is null)
        {
            MediaInfoReport = "No media loaded.";
            return MediaInfoReport;
        }

        var telemetry = _engine.GetLiveTelemetry();
        MediaMetadata? probed = null;
        if (_metadataExtractor is not null &&
            Uri.TryCreate(media.SourceUri, UriKind.Absolute, out var uri) &&
            uri.IsFile &&
            File.Exists(media.SourceUri))
        {
            var probeResult = await _metadataExtractor.ExtractAsync(media.SourceUri, cancellationToken).ConfigureAwait(false);
            if (probeResult.IsSuccess)
            {
                probed = probeResult.Value;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Title: {probed?.Title ?? media.DisplayName}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Source: {media.SourceUri}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Type: {media.MediaType} | Duration: {TimecodeFormatter.Format(_engine.Duration > TimeSpan.Zero ? _engine.Duration : media.Duration)}");
        if (!string.IsNullOrWhiteSpace(probed?.Artist) || !string.IsNullOrWhiteSpace(probed?.Album))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"Artist: {probed?.Artist ?? "—"} | Album: {probed?.Album ?? "—"}");
        }

        var vCodec = telemetry.VideoCodec ?? probed?.VideoCodec ?? "none";
        var w = telemetry.Width > 0 ? telemetry.Width : (probed?.Width ?? 0);
        var h = telemetry.Height > 0 ? telemetry.Height : (probed?.Height ?? 0);
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Video: {vCodec} | {w}x{h} @ {telemetry.Fps:0.##} fps | HDR: {(probed?.IsHdr == true ? "Yes" : "No")}"));

        var aCodec = telemetry.AudioCodec ?? probed?.AudioCodec ?? "none";
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Audio: {aCodec} | {telemetry.AudioChannels} ch @ {telemetry.AudioSampleRate} Hz"));
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Stream Stats: Read {telemetry.ReadBytes / 1024.0:0.0} KB | Bitrate {telemetry.DemuxBitrateKbps:0.0} kbps | Decoded {telemetry.DecodedVideoFrames} frames (Lost {telemetry.LostVideoFrames})"));
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Pipeline: HW={(_engine.UseHardwareDecoding ? _engine.HardwareDecoderProfile : "Software")} | AudioOut={_engine.AudioOutputEngine} | Buffer={_engine.FileCachingMs}ms/{_engine.NetworkCachingMs}ms"));

        var text = sb.ToString().TrimEnd();
        _dispatcher.Invoke(() =>
        {
            MediaInfoReport = text;
            InfoTitle = probed?.Title ?? media.DisplayName;
            InfoArtist = string.IsNullOrWhiteSpace(probed?.Artist) ? "—" : probed.Artist;
            InfoAlbum = string.IsNullOrWhiteSpace(probed?.Album) ? "—" : probed.Album;
            InfoGenre = probed?.Year is int yr ? yr.ToString(CultureInfo.InvariantCulture) : media.MediaType.ToString();
            InfoDuration = TimecodeFormatter.Format(_engine.Duration > TimeSpan.Zero ? _engine.Duration : media.Duration);
            InfoSource = media.SourceUri;
            InfoCodecDetails = string.Create(
                CultureInfo.InvariantCulture,
                $"Stream 0 (Video)\n  Codec: {vCodec}\n  Resolution: {w}x{h}\n  Frame rate: {telemetry.Fps:0.##} fps\n  HDR: {(probed?.IsHdr == true ? "Yes" : "No")}\n\nStream 1 (Audio)\n  Codec: {aCodec}\n  Channels: {telemetry.AudioChannels}\n  Sample rate: {telemetry.AudioSampleRate} Hz\n\nDecoder & Output Pipeline\n  HW Decode: {(_engine.UseHardwareDecoding ? _engine.HardwareDecoderProfile : "Disabled (CPU)")}\n  Audio Output: {_engine.AudioOutputEngine}\n  Audio Normalize: {(_engine.AudioNormalize ? "On" : "Off")} | Deinterlace: {SelectedDeinterlaceMode}\n  File Cache: {_engine.FileCachingMs} ms | Net Cache: {_engine.NetworkCachingMs} ms");
            UpdateLiveTelemetryFields(telemetry);
        });
        return text;
    }

    public void RefreshLiveStatistics() => UpdateLiveTelemetryFields(_engine.GetLiveTelemetry());

    private void UpdateLiveTelemetryFields(LiveMediaTelemetry telemetry)
    {
        StatsReadKb = string.Create(CultureInfo.InvariantCulture, $"{telemetry.ReadBytes / 1024.0:0.0} KB");
        StatsDemuxBitrate = string.Create(CultureInfo.InvariantCulture, $"{telemetry.DemuxBitrateKbps:0.0} kbps");
        StatsInputBitrate = string.Create(CultureInfo.InvariantCulture, $"{telemetry.InputBitrateKbps:0.0} kbps");
        StatsDecodedVideo = telemetry.DecodedVideoFrames;
        StatsDisplayedPictures = telemetry.DisplayedPictures;
        StatsLostPictures = telemetry.LostVideoFrames;
        StatsDecodedAudio = telemetry.DecodedAudioBlocks;
        StatsPlayedAudioBuffers = telemetry.PlayedAudioBuffers;
        StatsLostAudioBuffers = telemetry.LostAudioBuffers;
    }

    partial void OnSelectedAspectRatioChanged(AspectRatioMode value)
    {
        _videoPolicy.ApplyTransforms(_videoPolicy.Transforms with { AspectRatio = value });
        _engine.SetAspectRatio(value);
    }

    partial void OnSelectedCropModeChanged(VideoCropMode value) => _engine.SetCropMode(value);
    partial void OnSelectedScaleModeChanged(VideoScaleMode value) => _engine.SetVideoScale(value);

    partial void OnIsDeinterlaceEnabledChanged(bool value)
    {
        var next = value ? (SelectedDeinterlaceMode == DeinterlaceAlgorithm.Off ? DeinterlaceAlgorithm.Yadif : SelectedDeinterlaceMode) : DeinterlaceAlgorithm.Off;
        if (SelectedDeinterlaceMode != next)
        {
            SelectedDeinterlaceMode = next;
        }
        else
        {
            _engine.SetDeinterlaceMode(next);
        }
    }

    partial void OnSelectedDeinterlaceModeChanged(DeinterlaceAlgorithm value)
    {
        _engine.SetDeinterlaceMode(value);
        var enabled = value != DeinterlaceAlgorithm.Off;
        if (IsDeinterlaceEnabled != enabled)
        {
            IsDeinterlaceEnabled = enabled;
        }
    }

    partial void OnIsAdjustEnabledChanged(bool value) => ApplyVideoAdjustments();
    partial void OnContrastChanged(float value) => ApplyVideoAdjustments();
    partial void OnBrightnessChanged(float value) => ApplyVideoAdjustments();
    partial void OnHueChanged(float value) => ApplyVideoAdjustments();
    partial void OnSaturationChanged(float value) => ApplyVideoAdjustments();
    partial void OnGammaChanged(float value) => ApplyVideoAdjustments();

    partial void OnSelectedVideoTransformChanged(VideoTransformMode value)
    {
        _engine.VideoTransform = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsInvertEnabledChanged(bool value)
    {
        _engine.InvertColors = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsSepiaEnabledChanged(bool value)
    {
        _engine.SepiaFilter = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsMirrorEnabledChanged(bool value)
    {
        _engine.MirrorFilter = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsNormalizeEnabledChanged(bool value)
    {
        _engine.AudioNormalize = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsKaraokeEnabledChanged(bool value)
    {
        _engine.AudioKaraoke = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnSelectedVisualizationChanged(AudioVisualizationMode value)
    {
        _engine.AudioVisualization = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnSharpenSigmaChanged(float value)
    {
        _engine.SharpenSigma = value;
        ScheduleDebouncedFilterReload();
    }

    partial void OnBlurSigmaChanged(float value)
    {
        _engine.BlurSigma = value;
        ScheduleDebouncedFilterReload();
    }

    partial void OnSelectedStylizeEffectChanged(VideoStylizeEffect value)
    {
        _engine.StylizeEffect = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsCompressorEnabledChanged(bool value) => ApplyCompressor(immediate: true);
    partial void OnCompressorThresholdDbChanged(float value) => ApplyCompressor(immediate: false);
    partial void OnCompressorRatioChanged(float value) => ApplyCompressor(immediate: false);
    partial void OnCompressorMakeupGainDbChanged(float value) => ApplyCompressor(immediate: false);

    partial void OnIsSpatializerEnabledChanged(bool value) => ApplySpatializer(immediate: true);
    partial void OnSpatializerRoomSizeChanged(float value) => ApplySpatializer(immediate: false);
    partial void OnSpatializerWidthChanged(float value) => ApplySpatializer(immediate: false);

    partial void OnIsStereoWidenerEnabledChanged(bool value)
    {
        _engine.StereoWidenerEnabled = value;
        _ = _engine.ReloadWithUpdatedFiltersAsync();
    }

    partial void OnIsMarqueeEnabledChanged(bool value) => ApplyMarqueeAndWatermark();
    partial void OnIsWatermarkEnabledChanged(bool value) => ApplyMarqueeAndWatermark();
    partial void OnWatermarkOpacityChanged(int value)
    {
        _engine.WatermarkOpacity = value;
    }

    partial void OnViewpointYawChanged(float value) => ApplyViewpoint();
    partial void OnViewpointPitchChanged(float value) => ApplyViewpoint();
    partial void OnViewpointRollChanged(float value) => ApplyViewpoint();
    partial void OnViewpointFovChanged(float value) => ApplyViewpoint();

    private void ApplyCompressor(bool immediate)
    {
        _engine.AudioCompressor = new AudioCompressorOptions(IsCompressorEnabled, CompressorThresholdDb, CompressorRatio, CompressorMakeupGainDb);
        if (immediate)
        {
            _ = _engine.ReloadWithUpdatedFiltersAsync();
        }
        else if (IsCompressorEnabled)
        {
            ScheduleDebouncedFilterReload();
        }
    }

    private void ApplySpatializer(bool immediate)
    {
        _engine.AudioSpatializer = new AudioSpatializerOptions(IsSpatializerEnabled, SpatializerRoomSize, SpatializerWidth);
        if (immediate)
        {
            _ = _engine.ReloadWithUpdatedFiltersAsync();
        }
        else if (IsSpatializerEnabled)
        {
            ScheduleDebouncedFilterReload();
        }
    }

    private void ScheduleDebouncedFilterReload()
    {
        _filterReloadCts?.Cancel();
        _filterReloadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _filterReloadCts = cts;
        _ = Task.Delay(260, cts.Token).ContinueWith(
            async t =>
            {
                if (!t.IsCanceled)
                {
                    await _engine.ReloadWithUpdatedFiltersAsync(cts.Token).ConfigureAwait(false);
                }
            },
            TaskScheduler.Default);
    }

    private void ApplyViewpoint() =>
        _engine.SetViewpoint(new Viewpoint360Options(ViewpointYaw, ViewpointPitch, ViewpointRoll, ViewpointFov));

    partial void OnAudioDelayChanged(TimeSpan value) => _engine.SetAudioDelay(value);
    partial void OnSelectedAudioChannelModeChanged(AudioChannelMode value) => _engine.SetAudioChannelMode(value);

    partial void OnSelectedAudioDeviceChanged(AudioDeviceInfo? value)
    {
        if (!_suppressAudioDeviceApply && value is not null)
        {
            _engine.SetAudioOutputDevice(value.Id);
        }
    }

    partial void OnSelectedAudioTrackChanged(AudioTrackInfo? value)
    {
        if (value is not null)
        {
            _engine.SetAudioTrack(value.Id);
        }
    }

    partial void OnSelectedVideoTrackChanged(VideoTrackInfo? value)
    {
        if (value is not null)
        {
            _engine.SetVideoTrack(value.Id);
        }
    }

    partial void OnSelectedSubtitleTrackChanged(SubtitleTrackInfo? value)
    {
        if (value is not null)
        {
            _engine.SetSubtitleTrack(value.Id);
        }
    }

    partial void OnSelectedTitleChanged(TitleInfo? value)
    {
        if (value is not null)
        {
            _engine.SetTitle(value.Index);
        }
    }

    partial void OnSelectedChapterChanged(ChapterInfo? value)
    {
        if (value is not null)
        {
            _engine.SetChapter(value.Index);
        }
    }

    partial void OnSelectedRendererChanged(RendererDeviceInfo? value)
    {
        if (value is null)
        {
            return;
        }

        if (_engine.SetRenderer(value.Name))
        {
            RendererStatus = $"Casting to {value.Name} ({value.Type})";
        }
        else
        {
            RendererStatus = $"Failed to attach renderer '{value.Name}'.";
        }
    }

    private void ApplyVideoAdjustments()
    {
        var opts = new VideoAdjustOptions(IsAdjustEnabled, Contrast, Brightness, Hue, Saturation, Gamma);
        _videoPolicy.ApplyAdjustments(opts);
        _engine.SetVideoAdjustments(_videoPolicy.Adjustments);
    }

    private void OnPlaybackStateChanged(PlaybackStateChangedEvent evt)
    {
        if (evt.Current == PlaybackState.Playing)
        {
            RefreshAudioDevices();
            RefreshTracks();
        }
        else if (evt.Current == PlaybackState.Opening)
        {
            _pointA = null;
            _dispatcher.Invoke(() =>
            {
                AbLoopStatus = "A-B Loop: Off";
                MetadataSaveStatus = string.Empty;
            });
        }
    }

    private void OnEngineLogMessage(EngineLogMessageEvent evt)
    {
        var line = FormatLogLine(evt);
        _dispatcher.Invoke(() =>
        {
            _rawLogs.Add(evt);
            while (_rawLogs.Count > 300)
            {
                _rawLogs.RemoveAt(0);
            }

            LogMessages.Add(line);
            while (LogMessages.Count > 300)
            {
                LogMessages.RemoveAt(0);
            }

            if (MatchesLogFilter(evt))
            {
                FilteredLogMessages.Add(line);
                while (FilteredLogMessages.Count > 300)
                {
                    FilteredLogMessages.RemoveAt(0);
                }
            }
        });
    }

    private int _disposed;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var filterCts = Interlocked.Exchange(ref _filterReloadCts, null);
        if (filterCts is not null)
        {
            try
            {
                filterCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            filterCts.Dispose();
        }

        CancelTimelinePreviewRequest();
        _stateSub.Dispose();
        _logSub.Dispose();
    }

    private async Task LoadTimelinePreviewAsync(
        string mediaPath,
        TimeSpan position,
        CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(180), cancellation.Token);
            if (_timelineThumbnailService is null)
            {
                return;
            }

            var result = await _timelineThumbnailService.GetThumbnailAsync(
                mediaPath,
                position,
                cancellation.Token);

            if (!IsCurrentTimelinePreviewRequest(cancellation))
            {
                return;
            }

            if (result.IsFailure)
            {
                if (result.Error.Code != MediaErrorCode.Cancelled)
                {
                    SeekPreviewErrorText = "Preview unavailable";
                }

                return;
            }

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(result.Value, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            SeekPreviewImage = image;
            IsSeekPreviewImageVisible = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
            SetTimelinePreviewUnavailable(cancellation);
        }
        catch (UnauthorizedAccessException)
        {
            SetTimelinePreviewUnavailable(cancellation);
        }
        catch (FormatException)
        {
            SetTimelinePreviewUnavailable(cancellation);
        }
        finally
        {
            Interlocked.CompareExchange(ref _seekPreviewCancellation, null, cancellation);
            cancellation.Dispose();
        }
    }

    private void SetTimelinePreviewUnavailable(CancellationTokenSource cancellation)
    {
        if (IsCurrentTimelinePreviewRequest(cancellation))
        {
            SeekPreviewErrorText = "Preview unavailable";
        }
    }

    private bool IsCurrentTimelinePreviewRequest(CancellationTokenSource cancellation) =>
        ReferenceEquals(Volatile.Read(ref _seekPreviewCancellation), cancellation) &&
        !cancellation.IsCancellationRequested;

    private void CancelTimelinePreviewRequest()
    {
        Interlocked.Exchange(ref _seekPreviewCancellation, null)?.Cancel();
    }

    private static string FormatTimelinePosition(TimeSpan position) =>
        position.TotalHours >= 1
            ? position.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            : position.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
}
