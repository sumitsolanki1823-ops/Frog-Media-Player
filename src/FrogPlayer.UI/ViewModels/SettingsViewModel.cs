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
    private int _fileCachingMs = 300;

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

    public IReadOnlyList<string> AvailableThemes { get; } = ["FrogCobalt", "FrogDark", "FrogLight", "FrogEmerald"];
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
        ResumePlayback = loaded.ResumePlayback;
        LoudnessTargetLufs = loaded.LoudnessTargetLufs;
        SubtitleFontSize = loaded.SubtitleFontSize > 0 ? loaded.SubtitleFontSize : 22.0;
        QuitAtEndOfPlaylist = loaded.QuitAtEndOfPlaylist;
        ShowFullscreenController = loaded.ShowFullscreenController;
        MouseHideTimeoutMs = loaded.MouseHideTimeoutMs > 0 ? loaded.MouseHideTimeoutMs : 2200;
        PauseOnMinimize = loaded.PauseOnMinimize;
        FileCachingMs = loaded.FileCachingMs > 0 ? loaded.FileCachingMs : 300;
        NetworkCachingMs = loaded.NetworkCachingMs > 0 ? loaded.NetworkCachingMs : 1000;
        UseRtspOverTcp = loaded.UseRtspOverTcp;
        ShowSeekbarThumbnails = loaded.ShowSeekbarThumbnails;
        PreferredQuality = string.IsNullOrWhiteSpace(loaded.PreferredQuality) ? "Auto" : loaded.PreferredQuality;
        AutoQualityBySpeed = loaded.AutoQualityBySpeed;
        RecentMediaPaths = loaded.RecentMediaPaths;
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

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        var current = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var updated = current with
        {
            Theme = SelectedTheme,
            EnableHardwareDecoding = EnableHardwareDecoding,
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
        };

        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        _applyThemeCallback?.Invoke(SelectedTheme);
        SaveStatus = $"Saved ({DateTime.Now:HH:mm:ss})";
    }

    partial void OnSelectedThemeChanged(string value) => _applyThemeCallback?.Invoke(value);
}
