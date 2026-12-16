using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using FrogPlayer.App.DependencyInjection;
using FrogPlayer.AudioEngine;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Library;
using FrogPlayer.MediaEngine;
using FrogPlayer.UI.ViewModels;
using FrogPlayer.VideoEngine;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FrogPlayer.UIAutomationTests;

public sealed class FullStudioViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogStudioTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task FullStudioViewModels_CoordinateLibraryEqualizerStreamingAndSettings()
    {
        Directory.CreateDirectory(_tempDir);
        var mediaFolder = Path.Combine(_tempDir, "Media");
        Directory.CreateDirectory(mediaFolder);
        await File.WriteAllBytesAsync(Path.Combine(mediaFolder, "river.mp4"), [1, 2, 3, 4]);

        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();

        await studio.Library.ScanFolderAsync(mediaFolder);
        Assert.Single(studio.Library.Entries);

        studio.Equalizer.SelectPresetCommand.Execute("Bass Boost");
        Assert.NotNull(coordinator.CurrentEqualizer);
        Assert.Equal("Bass Boost", coordinator.CurrentEqualizer.Name);

        studio.VideoControls.SelectedAspectRatio = AspectRatioMode.Ratio21x9;
        Assert.Equal(AspectRatioMode.Ratio21x9, coordinator.CurrentAspectRatio);

        studio.Streaming.StreamUrl = "https://stream.example.com/pond.m3u8";
        await studio.Streaming.OpenStreamCommand.ExecuteAsync(null);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        studio.Settings.SelectedTheme = "FrogEmerald";
        await studio.Settings.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Saved", studio.Settings.SaveStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VlcFeatureParity_AdjustmentsCropScaleAudioSyncChaptersPlaylistAndResumeWorkEndToEnd()
    {
        Directory.CreateDirectory(_tempDir);
        var folder = Path.Combine(_tempDir, "Album");
        Directory.CreateDirectory(folder);
        var trackPath = Path.Combine(folder, "01_pond.mp4");
        await File.WriteAllBytesAsync(trackPath, [1, 2, 3, 4]);

        var dbPath = Path.Combine(_tempDir, "parity.db");
        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "parity_settings.json"), dbPath, useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();
        var libraryStore = services.GetRequiredService<IMediaLibraryStore>();

        await libraryStore.InitializeAsync();
        await studio.Playlist.OpenFolderAsync(folder);
        Assert.Single(studio.Playlist.Queue);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // Video color adjustments, crop, scale, frame step
        studio.VideoControls.IsAdjustEnabled = true;
        studio.VideoControls.Brightness = 1.25f;
        studio.VideoControls.Contrast = 1.15f;
        studio.VideoControls.Saturation = 1.4f;
        Assert.True(coordinator.CurrentAdjustments.IsEnabled);
        Assert.Equal(1.25f, coordinator.CurrentAdjustments.Brightness);

        studio.VideoControls.SelectedCropMode = VideoCropMode.Ratio16x9;
        studio.VideoControls.SelectedScaleMode = VideoScaleMode.OneAndHalf;
        Assert.Equal(VideoCropMode.Ratio16x9, coordinator.CurrentCropMode);
        Assert.Equal(VideoScaleMode.OneAndHalf, coordinator.CurrentScaleMode);

        studio.VideoControls.StepFrameCommand.Execute(null);
        Assert.Equal(PlaybackState.Paused, studio.Transport.PlaybackState);

        // Audio channel mode, delay, EQ 8 presets
        studio.VideoControls.SelectedAudioChannelMode = AudioChannelMode.Dolby;
        studio.VideoControls.NudgeAudioDelayCommand.Execute(150.0);
        Assert.Equal(AudioChannelMode.Dolby, coordinator.CurrentChannelMode);
        Assert.Equal(TimeSpan.FromMilliseconds(150), coordinator.AudioDelay);
        Assert.Equal("+150 ms", studio.VideoControls.FormattedAudioDelay);

        studio.Equalizer.SelectPresetCommand.Execute("Podcast");
        Assert.NotNull(coordinator.CurrentEqualizer);
        Assert.Equal("Podcast", coordinator.CurrentEqualizer.Name);

        // Chapters & Media Info inspection
        Assert.NotEmpty(studio.VideoControls.Chapters);
        var report = await studio.VideoControls.InspectMediaInfoAsync();
        Assert.Contains("01_pond", report, StringComparison.Ordinal);

        // Save Playlist roundtrip (.m3u8)
        var playlistOut = Path.Combine(_tempDir, "saved.m3u8");
        await studio.Playlist.SavePlaylistAsync(playlistOut);
        Assert.True(File.Exists(playlistOut));
        Assert.Contains("01_pond.mp4", await File.ReadAllTextAsync(playlistOut), StringComparison.Ordinal);

        // Resume position lookup
        await studio.Library.ScanFolderAsync(folder);
        await libraryStore.SaveWatchProgressAsync(Path.GetFullPath(trackPath), TimeSpan.FromSeconds(45), DateTime.UtcNow);
        Assert.Equal(TimeSpan.FromSeconds(45), await libraryStore.GetWatchProgressAsync(Path.GetFullPath(trackPath)));
    }

    [Fact]
    public async Task MainWindowAndFrogIconResources_InstantiateWithoutXamlErrorsOnSta()
    {
        Directory.CreateDirectory(_tempDir);
        Exception? failure = null;

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "ui_settings.json"), Path.Combine(_tempDir, "ui_library.db"), useNativeLibVlc: true)
            .BuildServiceProvider();

        var staThread = new Thread(() =>
        {
            try
            {
                if (System.Windows.Application.Current is null)
                {
                    var app = new FrogPlayer.App.App
                    {
                        ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown,
                    };
                    app.InitializeComponent();
                }

                var icoStream = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/FrogPlayer.App;component/Assets/FrogPlayerIcon.ico", UriKind.Absolute));
                var pngStream = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/FrogPlayer.App;component/Assets/FrogPlayerIcon.png", UriKind.Absolute));
                Assert.NotNull(icoStream);
                Assert.NotNull(pngStream);

                var window = services.GetRequiredService<FrogPlayer.App.MainWindow>();
                Assert.NotNull(window.Icon);
                var workArea = System.Windows.SystemParameters.WorkArea;
                Assert.True(window.Width <= workArea.Width || window.Width <= 980);
                Assert.True(window.Height <= workArea.Height || window.Height <= 620);

                var vm = services.GetRequiredService<MainPlayerViewModel>();
                var fx = new FrogPlayer.App.Dialogs.EffectsDialog(vm);
                var info = new FrogPlayer.App.Dialogs.MediaInfoDialog(vm);
                var openMedia = new FrogPlayer.App.Dialogs.OpenMediaDialog(vm);
                var prefs = new FrogPlayer.App.Dialogs.PreferencesDialog(vm);
                var lib = new FrogPlayer.App.Dialogs.LibraryDialog(vm);
                var msgs = new FrogPlayer.App.Dialogs.MessagesDialog(vm);
                fx.Close();
                info.Close();
                openMedia.Close();
                prefs.Close();
                lib.Close();
                msgs.Close();

                window.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public async Task OpeningNewFileWhilePlaying_SwitchesImmediatelyAndSupportsBookmarksClipboardAndQuitAtEnd()
    {
        Directory.CreateDirectory(_tempDir);
        var file1 = Path.Combine(_tempDir, "first.mp4");
        var file2 = Path.Combine(_tempDir, "second.mp4");
        await File.WriteAllBytesAsync(file1, [1, 2, 3]);
        await File.WriteAllBytesAsync(file2, [4, 5, 6]);

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "fx_settings.json"), Path.Combine(_tempDir, "fx.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();

        await studio.HandleDroppedPathsAsync([file1]);
        Assert.Equal("first", studio.Playlist.CurrentItem?.DisplayName);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // Opening a second file while playing must switch playback immediately (regression fix)
        await studio.HandleDroppedPathsAsync([file2]);
        Assert.Equal("second", studio.Playlist.CurrentItem?.DisplayName);
        Assert.Equal("second", coordinator.CurrentMedia?.DisplayName);
        Assert.Equal(2, studio.RecentMedia.Count);

        // Volume boost up to 200%, remaining time toggle, and bookmarks
        studio.Transport.AdjustVolumeCommand.Execute(1.0);
        Assert.Equal(1.85, studio.Transport.Volume, precision: 2);
        studio.Transport.AdjustVolumeCommand.Execute(1.0);
        Assert.Equal(2.0, studio.Transport.Volume, precision: 2);
        studio.Transport.ToggleRemainingTimeCommand.Execute(null);
        Assert.True(studio.Transport.ShowRemainingTime);

        await coordinator.SeekAsync(TimeSpan.FromSeconds(30));
        studio.VideoControls.AddBookmarkCommand.Execute(null);
        Assert.Single(studio.VideoControls.Bookmarks);

        // Deinterlace mode, transform, video/audio filters, visualization, OSD & clipboard URI open
        studio.VideoControls.SelectedDeinterlaceMode = DeinterlaceAlgorithm.Yadif2x;
        studio.VideoControls.SelectedVideoTransform = VideoTransformMode.Rotate90;
        studio.VideoControls.IsInvertEnabled = true;
        studio.VideoControls.IsSepiaEnabled = true;
        studio.VideoControls.IsNormalizeEnabled = true;
        studio.VideoControls.SelectedVisualization = AudioVisualizationMode.Spectrum;
        Assert.True(studio.VideoControls.IsDeinterlaceEnabled);
        Assert.Equal(VideoTransformMode.Rotate90, coordinator.VideoTransform);
        Assert.True(coordinator.InvertColors);
        Assert.True(coordinator.SepiaFilter);
        Assert.True(coordinator.AudioNormalize);
        Assert.Equal(AudioVisualizationMode.Spectrum, coordinator.AudioVisualization);
        studio.ShowOsd("Test OSD");
        Assert.Equal("Test OSD", studio.OsdMessage);

        Assert.True(await studio.OpenFromClipboardTextAsync("https://example.org/frog.m3u8"));
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // Quit at end of playlist
        var closeTriggered = false;
        studio.CloseRequested += (_, _) => closeTriggered = true;
        studio.Settings.QuitAtEndOfPlaylist = true;
        await studio.Playlist.ClearQueueCommand.ExecuteAsync(null);
        await studio.HandleDroppedPathsAsync([file1]);
        await coordinator.OpenAsync(new FrogPlayer.Domain.Media.MediaItem(Guid.NewGuid(), file1, "first", FrogPlayer.Domain.Media.MediaType.Video, TimeSpan.FromSeconds(10)));
        coordinator.AdvancePosition(TimeSpan.FromSeconds(10));
        Assert.True(closeTriggered);
        await studio.Settings.SaveCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task VlcFullscreenControllerCycleCommandsAndPauseOnMinimize_WorkCleanly()
    {
        Directory.CreateDirectory(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "vlc_fs_settings.json");
        var sample = Path.Combine(_tempDir, "cinema.mp4");
        await File.WriteAllBytesAsync(sample, [1, 2, 3, 4]);

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "fs.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        await studio.HandleDroppedPathsAsync([sample]);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // Fullscreen floating controller visibility + PauseOnMinimize
        studio.Settings.PauseOnMinimize = true;
        studio.Settings.ShowFullscreenController = true;
        studio.Settings.MouseHideTimeoutMs = 1500;
        await studio.Settings.SaveCommand.ExecuteAsync(null);

        studio.IsFullscreenControlsVisible = true;
        Assert.True(studio.IsFullscreenControlsVisible);

        await studio.HandleWindowMinimizedStateAsync(isMinimized: true);
        Assert.Equal(PlaybackState.Paused, studio.Transport.PlaybackState);
        await studio.HandleWindowMinimizedStateAsync(isMinimized: false);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // VLC cycle commands + OSD feedback
        var initialAspect = studio.VideoControls.SelectedAspectRatio;
        studio.VideoControls.CycleAspectRatioCommand.Execute(null);
        Assert.NotEqual(initialAspect, studio.VideoControls.SelectedAspectRatio);
        Assert.Contains("Aspect Ratio:", studio.OsdMessage, StringComparison.Ordinal);

        var initialCrop = studio.VideoControls.SelectedCropMode;
        studio.VideoControls.CycleCropModeCommand.Execute(null);
        Assert.NotEqual(initialCrop, studio.VideoControls.SelectedCropMode);

        var initialScale = studio.VideoControls.SelectedScaleMode;
        studio.VideoControls.CycleScaleModeCommand.Execute(null);
        Assert.NotEqual(initialScale, studio.VideoControls.SelectedScaleMode);

        var initialDeinterlace = studio.VideoControls.SelectedDeinterlaceMode;
        studio.VideoControls.CycleDeinterlaceModeCommand.Execute(null);
        Assert.NotEqual(initialDeinterlace, studio.VideoControls.SelectedDeinterlaceMode);

        studio.VideoControls.CycleAudioTrackCommand.Execute(null);
        studio.VideoControls.CycleSubtitleTrackCommand.Execute(null);
        studio.VideoControls.CycleAudioDeviceCommand.Execute(null);

        // Reload settings to confirm round-trip persistence
        await using var reloadedServices = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "fs2.db"), useNativeLibVlc: false)
            .BuildServiceProvider();
        var reloadedSettings = reloadedServices.GetRequiredService<SettingsViewModel>();
        await reloadedSettings.LoadAsync();
        Assert.True(reloadedSettings.PauseOnMinimize);
        Assert.True(reloadedSettings.ShowFullscreenController);
        Assert.Equal(1500, reloadedSettings.MouseHideTimeoutMs);
    }

    [Fact]
    public async Task ReaDeepScanPowerFeatures_Filters360ViewpointMarqueeMetadataAndDiscovery_WorkEndToEnd()
    {
        Directory.CreateDirectory(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "power_settings.json");
        var mediaPath = Path.Combine(_tempDir, "vr_clip.mp4");
        await File.WriteAllBytesAsync(mediaPath, [1, 2, 3, 4]);

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "power.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();

        await studio.HandleDroppedPathsAsync([mediaPath]);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);

        // Audio DRC compressor, 3D spatializer & stereo widener
        studio.VideoControls.IsCompressorEnabled = true;
        studio.VideoControls.CompressorThresholdDb = -14.0f;
        studio.VideoControls.CompressorRatio = 6.0f;
        studio.VideoControls.CompressorMakeupGainDb = 5.0f;
        studio.VideoControls.IsSpatializerEnabled = true;
        studio.VideoControls.SpatializerRoomSize = 0.9f;
        studio.VideoControls.SpatializerWidth = 3.5f;
        studio.VideoControls.IsStereoWidenerEnabled = true;
        Assert.True(coordinator.AudioCompressor.IsEnabled);
        Assert.Equal(-14.0f, coordinator.AudioCompressor.ThresholdDb);
        Assert.True(coordinator.AudioSpatializer.IsEnabled);
        Assert.True(coordinator.StereoWidenerEnabled);

        // Video sharpen, gaussian blur, stylize & 360 VR viewpoint
        studio.VideoControls.SharpenSigma = 0.75f;
        studio.VideoControls.BlurSigma = 1.5f;
        studio.VideoControls.SelectedStylizeEffect = VideoStylizeEffect.OldMovie;
        Assert.Equal(0.75f, coordinator.SharpenSigma);
        Assert.Equal(1.5f, coordinator.BlurSigma);
        Assert.Equal(VideoStylizeEffect.OldMovie, coordinator.StylizeEffect);

        studio.VideoControls.ViewpointYaw = 45.0f;
        studio.VideoControls.ViewpointPitch = -15.0f;
        studio.VideoControls.ViewpointFov = 100.0f;
        Assert.Equal(45.0f, coordinator.ActiveViewpoint.Yaw);
        Assert.Equal(-15.0f, coordinator.ActiveViewpoint.Pitch);
        Assert.Equal(100.0f, coordinator.ActiveViewpoint.Fov);
        studio.VideoControls.ResetViewpointCommand.Execute(null);
        Assert.Equal(0.0f, coordinator.ActiveViewpoint.Yaw);
        Assert.Equal(80.0f, coordinator.ActiveViewpoint.Fov);

        // Marquee, disc menu navigation & metadata saving
        studio.VideoControls.MarqueeText = "Frog 360 Cinema";
        studio.VideoControls.IsMarqueeEnabled = true;
        Assert.True(coordinator.MarqueeEnabled);
        Assert.Equal("Frog 360 Cinema", coordinator.MarqueeText);

        studio.VideoControls.NavigateDiscMenuCommand.Execute("1");
        Assert.Equal(1, coordinator.LastNavigationMode);

        studio.VideoControls.InfoTitle = "Edited VR Clip";
        studio.VideoControls.InfoArtist = "Frog Studio";
        studio.VideoControls.SaveMetadataCommand.Execute(null);
        Assert.Contains("Metadata saved", studio.VideoControls.MetadataSaveStatus, StringComparison.Ordinal);
        Assert.Equal("Edited VR Clip", coordinator.CurrentMedia?.DisplayName);

        // Service discovery & File/Network caching settings persistence
        Assert.NotEmpty(studio.Streaming.ServiceDiscoveryCategories);
        await studio.Streaming.ScanServicesCommand.ExecuteAsync(null);
        Assert.False(string.IsNullOrWhiteSpace(studio.Streaming.ServiceDiscoveryStatus));

        studio.Settings.FileCachingMs = 600;
        studio.Settings.NetworkCachingMs = 2000;
        await studio.Settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(600, coordinator.FileCachingMs);
        Assert.Equal(2000, coordinator.NetworkCachingMs);

        await using var reloaded = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "power2.db"), useNativeLibVlc: false)
            .BuildServiceProvider();
        var reloadedSettings = reloaded.GetRequiredService<SettingsViewModel>();
        await reloadedSettings.LoadAsync();
        Assert.Equal(600, reloadedSettings.FileCachingMs);
        Assert.Equal(2000, reloadedSettings.NetworkCachingMs);
    }

    [Fact]
    public async Task NetworkStreamQueueBufferingMessagesFilterAndRtspSetting_WorkCleanly()
    {
        Directory.CreateDirectory(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "stream-tools-settings.json");

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "stream-tools.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();
        var eventBus = services.GetRequiredService<IMediaEventBus>();

        // 1. Bare host auto-prefix + enqueue to playlist
        studio.Streaming.StreamUrl = "stream.example.com/live/channel.m3u8";
        studio.Streaming.EnqueueStreamCommand.Execute(null);
        Assert.Single(studio.Playlist.Queue);
        Assert.Equal("https://stream.example.com/live/channel.m3u8", studio.Playlist.Queue[0].SourceUri);
        Assert.Contains("Enqueued", studio.Streaming.ValidationMessage);

        // 2. VLC bind MRL (udp://@:1234) + RTSP over TCP toggle & persistence
        studio.Streaming.UseRtspOverTcp = true;
        Assert.True(coordinator.UseRtspOverTcp);
        Assert.True(studio.Settings.UseRtspOverTcp);

        studio.Streaming.StreamUrl = "udp://@:1234";
        await studio.Streaming.OpenStreamCommand.ExecuteAsync(null);
        Assert.True(studio.Streaming.IsLastOpenSucceeded);
        Assert.Equal(PlaybackState.Playing, studio.Transport.PlaybackState);
        Assert.Equal("udp://@:1234", studio.Playlist.CurrentItem?.SourceUri);

        // 3. Buffering event updates Transport.StatusBanner and clears cleanly at 100%
        eventBus.Publish(new PlaybackBufferingEvent(42f));
        Assert.Contains("Buffering", studio.Transport.StatusBanner);
        Assert.Contains("42", studio.Transport.StatusBanner);
        Assert.Contains("Buffering", studio.Streaming.ValidationMessage);

        eventBus.Publish(new PlaybackBufferingEvent(100f));
        Assert.DoesNotContain("Buffering", studio.Transport.StatusBanner ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        // 4. Messages filter + search + export
        eventBus.Publish(new EngineLogMessageEvent(DateTime.UtcNow, "error", "http", "403 Forbidden from origin"));
        eventBus.Publish(new EngineLogMessageEvent(DateTime.UtcNow, "debug", "demux", "read frame header"));

        studio.VideoControls.LogSeverityFilter = "error";
        studio.VideoControls.LogSearchQuery = "403";
        Assert.Single(studio.VideoControls.FilteredLogMessages);
        Assert.Contains("403 Forbidden", studio.VideoControls.FilteredLogMessages[0]);

        var logExportPath = Path.Combine(_tempDir, "exported-messages.txt");
        studio.VideoControls.ExportLogsToFile(logExportPath);
        Assert.True(File.Exists(logExportPath));
        Assert.Contains("403 Forbidden", await File.ReadAllTextAsync(logExportPath));

        // 5. Settings persistence for UseRtspOverTcp and ShowSeekbarThumbnails
        studio.Settings.UseRtspOverTcp = true;
        studio.Settings.ShowSeekbarThumbnails = false;
        await studio.Settings.SaveCommand.ExecuteAsync(null);

        await using var reloaded = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "stream-tools-2.db"), useNativeLibVlc: false)
            .BuildServiceProvider();
        var reloadedSettings = reloaded.GetRequiredService<SettingsViewModel>();
        await reloadedSettings.LoadAsync();
        Assert.True(reloadedSettings.UseRtspOverTcp);
        Assert.False(reloadedSettings.ShowSeekbarThumbnails);
    }

    [Fact]
    public async Task NativeLibVlc_PlaysHttpAndM3uPlaylistSubItems_OverLocalHttpServer()
    {
        Directory.CreateDirectory(_tempDir);
        byte[] wavBytes = BuildSilenceWavBytes(sampleRate: 8000, durationSeconds: 3);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(cts.Token);
                }
                catch
                {
                    break;
                }

                _ = Task.Run(async () =>
                {
                    using (client)
                    using (var stream = client.GetStream())
                    {
                        var buffer = new byte[4096];
                        int read = await stream.ReadAsync(buffer, cts.Token);
                        if (read <= 0)
                        {
                            return;
                        }

                        var requestLine = Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0];
                        var path = requestLine.Split(' ').Length > 1 ? requestLine.Split(' ')[1] : "/";

                        byte[] body;
                        string contentType;
                        if (path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase))
                        {
                            body = Encoding.UTF8.GetBytes($"#EXTM3U\n#EXTINF:3,Tone\nhttp://127.0.0.1:{port}/tone.wav\n");
                            contentType = "audio/x-mpegurl";
                        }
                        else
                        {
                            body = wavBytes;
                            contentType = "audio/wav";
                        }

                        var headers = Encoding.ASCII.GetBytes(
                            $"HTTP/1.1 200 OK\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\nAccept-Ranges: bytes\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(headers, cts.Token);
                        await stream.WriteAsync(body, cts.Token);
                    }
                }, cts.Token);
            }
        }, cts.Token);

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "native-stream.json"), Path.Combine(_tempDir, "native-stream.db"), useNativeLibVlc: true)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var engine = services.GetRequiredService<IMediaPlaybackEngine>();

        // Direct HTTP WAV stream
        studio.Streaming.StreamUrl = $"http://127.0.0.1:{port}/tone.wav";
        await studio.Streaming.OpenStreamCommand.ExecuteAsync(null);
        Assert.True(studio.Streaming.IsLastOpenSucceeded);
        await WaitUntilAsync(() => studio.Transport.PlaybackState == PlaybackState.Playing, TimeSpan.FromSeconds(10));
        Assert.True(
            studio.Transport.PlaybackState == PlaybackState.Playing && engine.State == PlaybackState.Playing,
            $"Direct HTTP stream state={studio.Transport.PlaybackState}, engine={engine.State}, status='{studio.Streaming.ValidationMessage}'");

        await studio.Transport.StopCommand.ExecuteAsync(null);

        // HTTP .m3u playlist -> resolves sub-item to /tone.wav and plays automatically
        studio.Streaming.StreamUrl = $"http://127.0.0.1:{port}/playlist.m3u";
        await studio.Streaming.OpenStreamCommand.ExecuteAsync(null);
        Assert.True(studio.Streaming.IsLastOpenSucceeded);
        await WaitUntilAsync(() => studio.Transport.PlaybackState == PlaybackState.Playing, TimeSpan.FromSeconds(10));
        Assert.True(
            studio.Transport.PlaybackState == PlaybackState.Playing && engine.State == PlaybackState.Playing,
            $"M3U sub-item stream state={studio.Transport.PlaybackState}, engine={engine.State}, status='{studio.Streaming.ValidationMessage}'");

        await studio.Transport.StopCommand.ExecuteAsync(null);
        cts.Cancel();
        listener.Stop();
        try { await serverTask; } catch { }
    }

    [Fact]
    public async Task StudioSectionsQualitySwitchPreservesSeekPosition()
    {
        Directory.CreateDirectory(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "studio-upgrade-settings.json");

        await using var services = new ServiceCollection()
            .AddFrogPlayerServices(settingsPath, Path.Combine(_tempDir, "studio-upgrade.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var studio = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();

        // 2. Quality switch preserves playback seek position & updates PreferredQuality setting
        var q360 = new StreamQualityOption("360p", "360p", 360, 30, "avc1", "mp4", 10_000_000, "https://cdn.example.com/360.mp4");
        var q1080 = new StreamQualityOption("1080p", "1080p Full HD", 1080, 60, "avc1", "mp4", 80_000_000, "https://cdn.example.com/1080.mp4", "https://cdn.example.com/audio.m4a");
        studio.Streaming.AvailableQualities.Add(q360);
        studio.Streaming.AvailableQualities.Add(q1080);

        await studio.Streaming.SwitchQualityCommand.ExecuteAsync(q360);
        await coordinator.SeekAsync(TimeSpan.FromSeconds(42));
        Assert.Equal(TimeSpan.FromSeconds(42), coordinator.Position);

        await studio.Streaming.SwitchQualityCommand.ExecuteAsync(q1080);
        Assert.Equal("1080p Full HD", studio.Streaming.CurrentQualityBadge);
        Assert.Equal("1080p", studio.Settings.PreferredQuality);
        Assert.Equal(TimeSpan.FromSeconds(42), coordinator.Position);
        Assert.Equal("https://cdn.example.com/audio.m4a", coordinator.CurrentMedia?.AudioSlaveUri);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }
            await Task.Delay(50);
        }
    }

    private static byte[] BuildSilenceWavBytes(int sampleRate, int durationSeconds)
    {
        int dataSize = sampleRate * 2 * durationSeconds;
        using var ms = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // Mono
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);
        writer.Write(new byte[dataSize]);
        writer.Flush();
        return ms.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    Directory.Delete(_tempDir, recursive: true);
                    break;
                }
                catch (IOException) when (i < 4)
                {
                    Thread.Sleep(40);
                }
                catch (IOException)
                {
                    // Best-effort cleanup in temp directory.
                }
            }
        }
    }
}
