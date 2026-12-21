namespace FrogPlayer.Domain.Playback;

public enum PlaybackState
{
    Stopped = 0,
    Opening = 1,
    Playing = 2,
    Paused = 3,
    Buffering = 4,
    Completed = 5,
    Error = 6,
}

public enum RepeatMode
{
    None = 0,
    RepeatOne = 1,
    RepeatAll = 2,
}

public sealed record StreamQualityOption(
    string Key,
    string Label,
    int Height,
    int Fps,
    string Codec,
    string Container,
    long EstimatedBytes,
    string VideoUrl,
    string? AudioUrl = null,
    bool IsAudioOnly = false,
    bool IsOriginal = false,
    bool IsAutoOption = false)
{
    public string FormattedSize => EstimatedBytes switch
    {
        <= 0 => "Size unknown",
        >= 1024L * 1024L * 1024L => $"{EstimatedBytes / (1024d * 1024d * 1024d):0.00} GB",
        >= 1024L * 1024L => $"{EstimatedBytes / (1024d * 1024d):0.0} MB",
        >= 1024L => $"{EstimatedBytes / 1024d:0.0} KB",
        _ => $"{EstimatedBytes} B",
    };

    public string DetailedDescription => IsAutoOption
        ? Label
        : IsAudioOnly
            ? $"{Label} ({Container.ToUpperInvariant()}, {Codec}, {FormattedSize})"
            : $"{Label}{(Fps > 30 ? $" {Fps}fps" : string.Empty)} • {Container.ToUpperInvariant()} ({Codec}) • {FormattedSize}";

    public override string ToString() => Label;
}

public sealed record ABRepeatRange(TimeSpan PointA, TimeSpan PointB)
{
    public bool IsValid => PointA >= TimeSpan.Zero && PointB > PointA + TimeSpan.FromMilliseconds(200);
}

public sealed record AudioTrackInfo(int Id, string Language, string Label, int Channels, int SampleRateHz);

public sealed record SubtitleTrackInfo(int Id, string Language, string Label, bool IsExternal);

public sealed record SubtitleCue(
    int Index,
    TimeSpan Start,
    TimeSpan End,
    string Text,
    string? RawStyle = null);

public sealed record EqualizerPreset(
    string Name,
    double PreAmpDb,
    IReadOnlyList<double> BandGainsDb);

public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 1;
    public string Theme { get; init; } = "FrogCobalt";
    public double Volume { get; init; } = 0.85;
    public bool IsMuted { get; init; }
    public double DefaultPlaybackSpeed { get; init; } = 1.0;
    public bool EnableHardwareDecoding { get; init; } = true;
    public string HardwareDecoderProfile { get; init; } = "Auto (D3D11VA)";
    public string AudioOutputEngine { get; init; } = "Auto";
    public bool EnableDynamicRangeNormalizer { get; init; }
    public string DefaultDeinterlace { get; init; } = "Off";
    public bool ResumePlayback { get; init; } = true;
    public double LoudnessTargetLufs { get; init; } = -18.0;
    public double SubtitleFontSize { get; init; } = 22.0;
    public bool QuitAtEndOfPlaylist { get; init; }
    public bool ShowFullscreenController { get; init; } = true;
    public int MouseHideTimeoutMs { get; init; } = 2200;
    public bool PauseOnMinimize { get; init; }
    public int FileCachingMs { get; init; } = 300;
    public int NetworkCachingMs { get; init; } = 1000;
    public bool UseRtspOverTcp { get; init; }
    public bool ShowSeekbarThumbnails { get; init; } = true;
    public string PreferredQuality { get; init; } = "Auto";
    public bool AutoQualityBySpeed { get; init; } = true;
    public string ActiveEqualizerPreset { get; init; } = "Flat";
    public IReadOnlyList<string> LibraryFolders { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> RecentMediaPaths { get; init; } = Array.Empty<string>();
    public bool AutomaticallyCheckForUpdates { get; init; } = true;
    public bool AutomaticallyDownloadUpdates { get; init; }
    public bool NotifyBeforeInstalling { get; init; } = true;
    public bool CheckForBetaUpdates { get; init; }
    public string UpdateChannel { get; init; } = "stable";
    public string UpdateManifestUrl { get; init; } =
        "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/latest/download/update.json";
    public string? UpdateBetaManifestUrl { get; init; }
    public string? DismissedUpdateVersion { get; init; }
}
