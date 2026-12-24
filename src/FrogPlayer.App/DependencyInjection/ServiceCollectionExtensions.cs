using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using FrogPlayer.AudioEngine;
using FrogPlayer.Conversion;
using FrogPlayer.Core.Events;
using FrogPlayer.Infrastructure.Diagnostics;
using FrogPlayer.Infrastructure.Processes;
using FrogPlayer.Input;
using FrogPlayer.Library;
using FrogPlayer.MediaEngine;
using FrogPlayer.Metadata;
using FrogPlayer.Playlists;
using FrogPlayer.Settings;
using FrogPlayer.Infrastructure.Updates;
using FrogPlayer.Subtitles;
using FrogPlayer.UI.Threading;
using FrogPlayer.UI.ViewModels;
using FrogPlayer.VideoEngine;
using Microsoft.Extensions.DependencyInjection;

namespace FrogPlayer.App.DependencyInjection;

public static class ThemePaletteManager
{
    public static void ApplyTheme(string themeName)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var (accent, accentHover, accentPressed, baseBg, elevatedBg, cardBg, border, textPrimary, textSecondary) = themeName switch
        {
            "FrogLight" => ("#2563EB", "#3B82F6", "#1D4ED8", "#F8FAFC", "#FFFFFF", "#F1F5F9", "#CBD5E1", "#0F172A", "#475569"),
            "FrogEmerald" => ("#22C55E", "#4ADE80", "#15803D", "#06120E", "#0B1F18", "#123026", "#1F4D3D", "#ECFDF5", "#86EFAC"),
            "FrogDark" => ("#10B981", "#34D399", "#047857", "#0B0F12", "#12181D", "#1C252C", "#2A3640", "#F8FAFC", "#94A3B8"),
            _ => ("#3B82F6", "#60A5FA", "#1D4ED8", "#090D12", "#11161E", "#1A222D", "#263140", "#F8FAFC", "#94A3B8"),
        };

        void SetBrush(string key, string hex) =>
            app.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        SetBrush("FrogAccentBrush", accent);
        SetBrush("FrogAccentHoverBrush", accentHover);
        SetBrush("FrogAccentPressedBrush", accentPressed);
        SetBrush("SurfaceBaseBrush", baseBg);
        SetBrush("SurfaceElevatedBrush", elevatedBg);
        SetBrush("SurfaceCardBrush", cardBg);
        SetBrush("BorderSubtleBrush", border);
        SetBrush("TextPrimaryBrush", textPrimary);
        SetBrush("TextSecondaryBrush", textSecondary);
    }
}

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFrogPlayerServices(
        this IServiceCollection services,
        string? settingsPath = null,
        string? libraryDbPath = null,
        bool useNativeLibVlc = true,
        string? keybindingsPath = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer");

        var resolvedSettingsPath = settingsPath ?? Path.Combine(appDataRoot, "settings.json");
        var resolvedDbPath = libraryDbPath ?? Path.Combine(appDataRoot, "library.db");
        var resolvedKeybindingsPath = keybindingsPath ??
            (settingsPath is not null
                ? Path.Combine(Path.GetDirectoryName(settingsPath) ?? appDataRoot, "keybindings.json")
                : Path.Combine(appDataRoot, "keybindings.json"));

        services.AddLogging();
        services.AddSingleton<IMediaEventBus, InMemoryMediaEventBus>();
        services.AddSingleton<SystemFfmpegProcessRunner>();
        services.AddSingleton<IFfmpegProcessRunner>(sp => sp.GetRequiredService<SystemFfmpegProcessRunner>());
        services.AddSingleton<IInteractiveFfmpegRunner>(sp => sp.GetRequiredService<SystemFfmpegProcessRunner>());
        services.AddSingleton<ISettingsStore>(_ => new JsonSettingsStore(resolvedSettingsPath));
        services.AddSingleton<IKeybindingService>(_ => new JsonKeybindingService(resolvedKeybindingsPath));
        services.AddSingleton<IMediaLibraryStore>(_ => new SqliteMediaLibraryStore(resolvedDbPath));
        services.AddSingleton<IMetadataExtractor, FfprobeMetadataExtractor>();
        services.AddSingleton<ITimelineThumbnailService, FfmpegTimelineThumbnailService>();
        services.AddSingleton<IMediaConverter, FfmpegMediaConverter>();
        services.AddSingleton<IRecordingService, FfmpegRecordingService>();
        services.AddSingleton<CrashDiagnosticsService>();
        services.AddSingleton<FrogPlayer.Core.Abstractions.IVlcUpdateEngine>(_ => new VlcUpdateEngine());
        services.AddSingleton<IAudioPipeline, ParametricEqualizer>();
        services.AddSingleton<IVideoRenderer, VideoPipelinePolicy>();
        services.AddSingleton<IMediaLibraryScanner, IncrementalLibraryScanner>();
        services.AddSingleton<PlaybackQueueManager>();
        services.AddSingleton<SrtSubtitleParser>();
        services.AddSingleton<WebVttSubtitleParser>();
        services.AddSingleton<AssSubtitleParser>();
        services.AddSingleton<MicroDvdSubtitleParser>();
        services.AddSingleton<FrogPlayer.Core.Abstractions.IMediaStreamMuxer, FfmpegMediaMuxer>();
        services.AddSingleton<FrogPlayer.Streaming.IStreamUrlResolver, FrogPlayer.Streaming.YtDlpStreamResolver>();

        if (useNativeLibVlc)
        {
            services.AddSingleton<LibVlcPlaybackEngine>();
            services.AddSingleton<IMediaPlaybackEngine>(sp => sp.GetRequiredService<LibVlcPlaybackEngine>());
            services.AddSingleton<ILibVlcPlayerProvider>(sp => sp.GetRequiredService<LibVlcPlaybackEngine>());
            services.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
        }
        else
        {
            services.AddSingleton<IMediaPlaybackEngine, PlaybackCoordinator>();
            services.AddSingleton<IUiDispatcher, ImmediateUiDispatcher>();
        }

        services.AddSingleton<TransportViewModel>();
        services.AddSingleton<PlaylistViewModel>();
        services.AddSingleton<SubtitleOverlayViewModel>();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<EqualizerViewModel>();
        services.AddSingleton<VideoControlsViewModel>();
        services.AddSingleton<ConversionViewModel>();
        services.AddSingleton<StreamingViewModel>();
        services.AddSingleton(sp => new SettingsViewModel(
            sp.GetRequiredService<ISettingsStore>(),
            useNativeLibVlc ? ThemePaletteManager.ApplyTheme : null));
        services.AddSingleton(sp => new UpdateViewModel(
            sp.GetRequiredService<SettingsViewModel>(),
            sp.GetRequiredService<FrogPlayer.Core.Abstractions.IVlcUpdateEngine>(),
            sp.GetRequiredService<IUiDispatcher>(),
            Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 3, 0)));
        services.AddSingleton<MainPlayerViewModel>();
        services.AddTransient<MainWindow>();

        return services;
    }
}
