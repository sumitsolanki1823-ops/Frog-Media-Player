using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Settings;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _store;
    private readonly Action<string>? _applyThemeCallback;

    [ObservableProperty]
    private string _selectedTheme = "FrogCobalt";

    [ObservableProperty]
    private bool _enableHardwareDecoding = true;

    [ObservableProperty]
    private string _hardwareDecoderProfile = "Auto (D3D11VA)";

    [ObservableProperty]
    private string _audioOutputEngine = "Auto";

    [ObservableProperty]
    private string _cinemaAudioMode = "Auto (PCM Decode)";

    [ObservableProperty]
    private bool _enableDynamicRangeNormalizer;

    [ObservableProperty]
    private string _defaultDeinterlace = "Off";

    [ObservableProperty]
    private bool _resumePlayback = true;

    [ObservableProperty]
    private double _loudnessTargetLufs = -18.0;

    [ObservableProperty]
    private double _subtitleFontSize = 22.0;

    [ObservableProperty]
    private bool _quitAtEndOfPlaylist;

    [ObservableProperty]
    private bool _showFullscreenController = true;

    [ObservableProperty]
    private int _mouseHideTimeoutMs = 2200;

    [ObservableProperty]
    private bool _pauseOnMinimize;

    [ObservableProperty]
    private int _fileCachingMs = 1000;

    [ObservableProperty]
    private int _networkCachingMs = 1000;

    [ObservableProperty]
    private bool _useRtspOverTcp;

    [ObservableProperty]
    private bool _showSeekbarThumbnails = true;

    [ObservableProperty]
    private string _preferredQuality = "Auto";

    [ObservableProperty]
    private bool _autoQualityBySpeed = true;

    [ObservableProperty]
    private string _saveStatus = string.Empty;

    [ObservableProperty]
    private bool _enableUpdateNotifications = true;

    [ObservableProperty]
    private int _updateCheckIntervalDays = 7;

    [ObservableProperty]
    private string _updateStatusUrl =
        "https://raw.githubusercontent.com/sumitsolanki1823-ops/Frog-Media-Player/main/build/updates/status";

    public DateTimeOffset? LastUpdateCheckUtc { get; private set; }

    public IReadOnlyList<string> AvailableThemes { get; } = ["FrogCobalt", "FrogDark", "FrogLight", "FrogEmerald"];
    public IReadOnlyList<string> AvailableHardwareProfiles { get; } =
        ["Auto (D3D11VA)", "DXVA2 (Legacy GPU)", "Direct3D11 Zero-Copy", "Software (FFmpeg CPU)"];
    public IReadOnlyList<string> AvailableAudioOutputEngines { get; } =
        ["Auto", "MMDevice (WASAPI)", "DirectSound", "WaveOut"];
    public IReadOnlyList<string> AvailableCinemaAudioModes { get; } =
    [
        "Auto (PCM Decode)",
        "Cinema Dialogue Boost (IMAX / 4K)",
        "HDMI / SPDIF Passthrough (AC-3 / DTS)",
        "HDMI HD Passthrough (TrueHD / DTS-HD)",
    ];
    public IReadOnlyList<string> AvailableDeinterlaceModes { get; } =
        ["Off", "Yadif", "Yadif2x", "Bob", "Linear"];
    public IReadOnlyList<string> AvailableQualityChoices { get; } =
        ["Auto", "2160p", "1440p", "1080p", "720p", "480p", "360p", "240p", "144p", "Original"];
    public IReadOnlyList<string> RecentMediaPaths { get; private set; } = Array.Empty<string>();

    public SettingsViewModel(ISettingsStore store, Action<string>? applyThemeCallback = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _applyThemeCallback = applyThemeCallback;
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        SelectedTheme = loaded.Theme;
        EnableHardwareDecoding = loaded.EnableHardwareDecoding;
        HardwareDecoderProfile = string.IsNullOrWhiteSpace(loaded.HardwareDecoderProfile) ? "Auto (D3D11VA)" : loaded.HardwareDecoderProfile;
        AudioOutputEngine = string.IsNullOrWhiteSpace(loaded.AudioOutputEngine) ? "Auto" : loaded.AudioOutputEngine;
        CinemaAudioMode = string.IsNullOrWhiteSpace(loaded.CinemaAudioMode) ? "Auto (PCM Decode)" : loaded.CinemaAudioMode;
        EnableDynamicRangeNormalizer = loaded.EnableDynamicRangeNormalizer;
        DefaultDeinterlace = string.IsNullOrWhiteSpace(loaded.DefaultDeinterlace) ? "Off" : loaded.DefaultDeinterlace;
        ResumePlayback = loaded.ResumePlayback;
        LoudnessTargetLufs = loaded.LoudnessTargetLufs;
        SubtitleFontSize = loaded.SubtitleFontSize > 0 ? loaded.SubtitleFontSize : 22.0;
        QuitAtEndOfPlaylist = loaded.QuitAtEndOfPlaylist;
        ShowFullscreenController = loaded.ShowFullscreenController;
        MouseHideTimeoutMs = loaded.MouseHideTimeoutMs > 0 ? loaded.MouseHideTimeoutMs : 2200;
        PauseOnMinimize = loaded.PauseOnMinimize;
        FileCachingMs = loaded.FileCachingMs > 0 ? loaded.FileCachingMs : 1000;
        NetworkCachingMs = loaded.NetworkCachingMs > 0 ? loaded.NetworkCachingMs : 1000;
        UseRtspOverTcp = loaded.UseRtspOverTcp;
        ShowSeekbarThumbnails = loaded.ShowSeekbarThumbnails;
        PreferredQuality = string.IsNullOrWhiteSpace(loaded.PreferredQuality) ? "Auto" : loaded.PreferredQuality;
        AutoQualityBySpeed = loaded.AutoQualityBySpeed;
        RecentMediaPaths = loaded.RecentMediaPaths;
        EnableUpdateNotifications = loaded.EnableUpdateNotifications;
        UpdateCheckIntervalDays = Math.Clamp(loaded.UpdateCheckIntervalDays, 0, 90);
        UpdateStatusUrl = string.IsNullOrWhiteSpace(loaded.UpdateStatusUrl)
            ? "https://raw.githubusercontent.com/sumitsolanki1823-ops/Frog-Media-Player/main/build/updates/status"
            : loaded.UpdateStatusUrl;
        LastUpdateCheckUtc = loaded.LastUpdateCheckUtc;
        _applyThemeCallback?.Invoke(SelectedTheme);
    }

    public async Task UpdateRecentMediaAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
    {
        RecentMediaPaths = paths;
        try
        {
            var current = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            await _store.SaveAsync(current with { RecentMediaPaths = paths }, cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Ignore shutdown races when DI container disposes store mid-save.
        }
    }

    public async Task RecordUpdateCheckTimestampAsync(DateTimeOffset timestampUtc, CancellationToken cancellationToken = default)
    {
        LastUpdateCheckUtc = timestampUtc;
        try
        {
            var current = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            await _store.SaveAsync(current with { LastUpdateCheckUtc = timestampUtc }, cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Ignore shutdown races when DI container disposes store mid-save.
        }
    }

    [RelayCommand]
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        var current = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var updated = current with
        {
            Theme = SelectedTheme,
            EnableHardwareDecoding = EnableHardwareDecoding,
            HardwareDecoderProfile = HardwareDecoderProfile,
            AudioOutputEngine = AudioOutputEngine,
            CinemaAudioMode = CinemaAudioMode,
            EnableDynamicRangeNormalizer = EnableDynamicRangeNormalizer,
            DefaultDeinterlace = DefaultDeinterlace,
            ResumePlayback = ResumePlayback,
            LoudnessTargetLufs = LoudnessTargetLufs,
            SubtitleFontSize = SubtitleFontSize,
            QuitAtEndOfPlaylist = QuitAtEndOfPlaylist,
            ShowFullscreenController = ShowFullscreenController,
            MouseHideTimeoutMs = MouseHideTimeoutMs,
            PauseOnMinimize = PauseOnMinimize,
            FileCachingMs = FileCachingMs,
            NetworkCachingMs = NetworkCachingMs,
            UseRtspOverTcp = UseRtspOverTcp,
            ShowSeekbarThumbnails = ShowSeekbarThumbnails,
            PreferredQuality = PreferredQuality,
            AutoQualityBySpeed = AutoQualityBySpeed,
            RecentMediaPaths = RecentMediaPaths,
            EnableUpdateNotifications = EnableUpdateNotifications,
            UpdateCheckIntervalDays = Math.Clamp(UpdateCheckIntervalDays, 0, 90),
            UpdateStatusUrl = UpdateStatusUrl,
            LastUpdateCheckUtc = LastUpdateCheckUtc,
        };

        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        _applyThemeCallback?.Invoke(SelectedTheme);
        SaveStatus = $"Saved ({DateTime.Now:HH:mm:ss})";
    }

    partial void OnSelectedThemeChanged(string value) => _applyThemeCallback?.Invoke(value);
}
