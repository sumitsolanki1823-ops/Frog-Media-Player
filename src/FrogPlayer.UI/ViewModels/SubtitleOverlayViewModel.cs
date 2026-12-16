using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.Subtitles;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class SubtitleOverlayViewModel : ObservableObject, IDisposable
{
    private readonly SrtSubtitleParser _srtParser;
    private readonly WebVttSubtitleParser _vttParser;
    private readonly AssSubtitleParser _assParser;
    private readonly MicroDvdSubtitleParser _microDvdParser;
    private readonly IUiDispatcher _dispatcher;
    private readonly IMediaPlaybackEngine? _engine;
    private readonly IDisposable _positionSub;
    private readonly IDisposable _stateSub;

    private readonly SubtitleCue[] _cueBuffer = new SubtitleCue[4];
    private readonly object _cueSync = new();
    private SubtitleCueIndex? _cueIndex;
    private TimeSpan _lastPosition = TimeSpan.Zero;
    private int _lastNativeSpuTrackId = -1;
    private bool _suppressNativeTrackSync;

    [ObservableProperty]
    private string _activeSubtitleText = string.Empty;

    [ObservableProperty]
    private bool _isSubtitleEnabled = true;

    [ObservableProperty]
    private double _subtitleFontSize = 22.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormattedDelay))]
    private TimeSpan _subtitleDelay = TimeSpan.Zero;

    [ObservableProperty]
    private string? _loadedSubtitleName;

    public string FormattedDelay => string.Create(
        CultureInfo.InvariantCulture,
        $"{(SubtitleDelay >= TimeSpan.Zero ? "+" : string.Empty)}{(int)Math.Round(SubtitleDelay.TotalMilliseconds)} ms");

    public SubtitleOverlayViewModel(
        SrtSubtitleParser srtParser,
        WebVttSubtitleParser vttParser,
        AssSubtitleParser assParser,
        MicroDvdSubtitleParser microDvdParser,
        IMediaEventBus eventBus,
        IUiDispatcher dispatcher,
        IMediaPlaybackEngine? engine = null)
    {
        ArgumentNullException.ThrowIfNull(srtParser);
        ArgumentNullException.ThrowIfNull(vttParser);
        ArgumentNullException.ThrowIfNull(assParser);
        ArgumentNullException.ThrowIfNull(microDvdParser);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _srtParser = srtParser;
        _vttParser = vttParser;
        _assParser = assParser;
        _microDvdParser = microDvdParser;
        _dispatcher = dispatcher;
        _engine = engine;

        _positionSub = eventBus.Subscribe<PlaybackPositionChangedEvent>(OnPositionChanged);
        _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnStateChanged);
    }

    /// <summary>
    /// Loads an external subtitle file through LibVLC when possible and falls back to the
    /// managed parsers for text formats. Never throws for missing, unreadable, or malformed
    /// files; the returned result carries a user-facing warning instead.
    /// </summary>
    public async Task<SubtitleLoadResult> LoadSubtitleFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            return SubtitleLoadResult.Skipped($"Subtitle file '{Path.GetFileName(filePath)}' was not found.");
        }

        var warning = SubtitleFormats.GetLoadWarning(filePath);

        if (_engine?.IsNativeSubtitleRenderer == true && SubtitleFormats.IsSupported(filePath))
        {
            if (TryAddNativeSubtitle(filePath))
            {
                PresentNativeSubtitle(filePath);
                return SubtitleLoadResult.Loaded(warning);
            }

            if (!SubtitleFormats.IsParsed(filePath))
            {
                return SubtitleLoadResult.Skipped(
                    warning ?? $"LibVLC could not open '{Path.GetFileName(filePath)}' as a subtitle track.");
            }

            warning ??= "LibVLC rejected the subtitle track; Frog Player rendered it with its built-in parser.";
        }

        if (!SubtitleFormats.IsParsed(filePath))
        {
            return SubtitleLoadResult.Skipped(
                warning ?? $"'{Path.GetExtension(filePath)}' subtitles are not supported.");
        }

        string content;
        try
        {
            content = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return SubtitleLoadResult.Skipped($"Could not read '{Path.GetFileName(filePath)}': {ex.Message}");
        }

        IReadOnlyList<SubtitleCue> cues;
        try
        {
            cues = Path.GetExtension(filePath).ToLowerInvariant() switch
            {
                ".vtt" => _vttParser.Parse(content),
                ".ass" or ".ssa" => _assParser.Parse(content),
                ".sub" => _microDvdParser.Parse(content),
                _ => _srtParser.Parse(content),
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return SubtitleLoadResult.Skipped($"Could not parse '{Path.GetFileName(filePath)}': {ex.Message}");
        }

        if (cues.Count == 0)
        {
            return SubtitleLoadResult.Skipped(
                warning ?? $"No subtitle cues were found in '{Path.GetFileName(filePath)}'.");
        }

        _cueIndex = new SubtitleCueIndex(cues);
        var fileName = Path.GetFileName(filePath);
        _dispatcher.Invoke(() =>
        {
            LoadedSubtitleName = fileName;
            IsSubtitleEnabled = true;
        });
        RefreshActiveCue(_lastPosition);
        return SubtitleLoadResult.Loaded(warning);
    }

    public static bool IsSupportedSubtitleFile(string path) => SubtitleFormats.IsSupported(path);

    private bool TryAddNativeSubtitle(string filePath)
    {
        try
        {
            return _engine?.AddSubtitleFile(filePath) == true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void PresentNativeSubtitle(string filePath)
    {
        var nativeName = Path.GetFileName(filePath);
        _dispatcher.Invoke(() =>
        {
            LoadedSubtitleName = nativeName;
            IsSubtitleEnabled = true;
            ActiveSubtitleText = string.Empty;
        });
    }

    [RelayCommand]
    private void ToggleSubtitles()
    {
        IsSubtitleEnabled = !IsSubtitleEnabled;
        RefreshActiveCue(_lastPosition);
    }

    [RelayCommand]
    private void NudgeDelay(double deltaMilliseconds)
    {
        SubtitleDelay += TimeSpan.FromMilliseconds(deltaMilliseconds);
        RefreshActiveCue(_lastPosition);
    }

    [RelayCommand]
    private void ResetDelay()
    {
        SubtitleDelay = TimeSpan.Zero;
        RefreshActiveCue(_lastPosition);
    }

    [RelayCommand]
    private void ClearSubtitles()
    {
        _cueIndex = null;
        _lastNativeSpuTrackId = -1;

        _suppressNativeTrackSync = true;
        try
        {
            IsSubtitleEnabled = false;
        }
        finally
        {
            _suppressNativeTrackSync = false;
        }

        if (_engine?.IsNativeSubtitleRenderer == true)
        {
            _engine.SetSubtitleTrack(-1);
        }

        _dispatcher.Invoke(() =>
        {
            LoadedSubtitleName = null;
            ActiveSubtitleText = string.Empty;
        });
    }

    private void OnPositionChanged(PlaybackPositionChangedEvent evt)
    {
        _lastPosition = evt.Position;
        RefreshActiveCue(evt.Position);
    }

    private void OnStateChanged(PlaybackStateChangedEvent evt)
    {
        if (evt.Current == PlaybackState.Opening && evt.Item is not null)
        {
            _lastPosition = TimeSpan.Zero;
            _cueIndex = null;
            _dispatcher.Invoke(() =>
            {
                LoadedSubtitleName = null;
                ActiveSubtitleText = string.Empty;
            });

            _ = TryAutoLoadSidecarAsync(evt.Item.SourceUri);
        }
        else if (evt.Current == PlaybackState.Stopped)
        {
            _lastPosition = TimeSpan.Zero;
            _dispatcher.Invoke(() => ActiveSubtitleText = string.Empty);
        }
    }

    private async Task TryAutoLoadSidecarAsync(string sourceUri)
    {
        if (!File.Exists(sourceUri))
        {
            return;
        }

        var dir = Path.GetDirectoryName(sourceUri);
        var stem = Path.GetFileNameWithoutExtension(sourceUri);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(stem))
        {
            return;
        }

        foreach (var ext in SubtitleFormats.SidecarExtensions)
        {
            var candidate = Path.Combine(dir, stem + ext);
            if (File.Exists(candidate))
            {
                await LoadSubtitleFileAsync(candidate).ConfigureAwait(false);
                return;
            }
        }
    }

    partial void OnIsSubtitleEnabledChanged(bool value)
    {
        if (_suppressNativeTrackSync)
        {
            return;
        }

        if (_engine?.IsNativeSubtitleRenderer == true)
        {
            if (!value)
            {
                var tracks = _engine.GetSubtitleTracks();
                var candidate = tracks.FirstOrDefault(static t => t.Id > 0);
                if (candidate is not null)
                {
                    _lastNativeSpuTrackId = candidate.Id;
                }

                _engine.SetSubtitleTrack(-1);
            }
            else if (_lastNativeSpuTrackId > 0)
            {
                _engine.SetSubtitleTrack(_lastNativeSpuTrackId);
            }
            else
            {
                var firstValid = _engine.GetSubtitleTracks().FirstOrDefault(static t => t.Id > 0);
                if (firstValid is not null)
                {
                    _lastNativeSpuTrackId = firstValid.Id;
                    _engine.SetSubtitleTrack(firstValid.Id);
                }
            }

            return;
        }

        RefreshActiveCue(_lastPosition);
    }

    partial void OnSubtitleDelayChanged(TimeSpan value)
    {
        _engine?.SetSubtitleDelay(value);
        RefreshActiveCue(_lastPosition);
    }

    private void RefreshActiveCue(TimeSpan position)
    {
        if (_engine?.IsNativeSubtitleRenderer == true)
        {
            if (!string.IsNullOrEmpty(ActiveSubtitleText))
            {
                _dispatcher.Invoke(() => ActiveSubtitleText = string.Empty);
            }

            return;
        }

        if (!IsSubtitleEnabled || _cueIndex is null || _cueIndex.Count == 0)
        {
            if (!string.IsNullOrEmpty(ActiveSubtitleText))
            {
                _dispatcher.Invoke(() => ActiveSubtitleText = string.Empty);
            }

            return;
        }

        string nextText;
        lock (_cueSync)
        {
            var count = _cueIndex.GetActiveCues(position, SubtitleDelay, _cueBuffer);
            nextText = count switch
            {
                0 => string.Empty,
                1 => _cueBuffer[0].Text,
                _ => string.Join('\n', _cueBuffer.AsSpan(0, count).ToArray().Select(static c => c.Text)),
            };
        }

        if (!string.Equals(ActiveSubtitleText, nextText, StringComparison.Ordinal))
        {
            _dispatcher.Invoke(() => ActiveSubtitleText = nextText);
        }
    }

    public void Dispose()
    {
        _positionSub.Dispose();
        _stateSub.Dispose();
    }
}
