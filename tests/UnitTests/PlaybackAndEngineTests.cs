using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FrogPlayer.AudioEngine;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Input;
using FrogPlayer.MediaEngine;
using FrogPlayer.Playlists;
using FrogPlayer.Streaming;
using FrogPlayer.VideoEngine;
using Xunit;

namespace FrogPlayer.UnitTests;

public sealed class PlaybackAndEngineTests
{
    private static readonly string[] ExpectedSampleQualityKeys = ["Auto", "2160p", "1080p", "720p", "360p", "144p"];
    [Fact]
    public void Keymap_DefaultsResolveAndCustomOverrideReplacesDefault()
    {
        var keymap = Keymap.Create(
            new KeymapDocument
            {
                ExtendsDefaults = true,
                Gestures = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    [CommandIds.OpenFile] = ["Ctrl+Shift+O"],
                },
            });

        Assert.Null(keymap.Resolve("O", GestureModifiers.Control));
        Assert.True(keymap.TryResolve("O", GestureModifiers.Control | GestureModifiers.Shift, out var command));
        Assert.Equal(CommandIds.OpenFile, command);
        Assert.Null(keymap.Resolve("O", GestureModifiers.Control));
    }

    [Fact]
    public void Keymap_ResolvesCustomGestureRegardlessOfLetterCase()
    {
        var keymap = Keymap.Create(
            new KeymapDocument
            {
                ExtendsDefaults = false,
                Gestures = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    [CommandIds.OpenFile] = ["ctrl+o"],
                },
            });

        Assert.Equal(CommandIds.OpenFile, keymap.Resolve("O", GestureModifiers.Control));
    }

    [Fact]
    public void Keymap_AliasesDisableAndMalformedDocumentFallback()
    {
        Assert.True(KeyGestureParser.TryParse("Esc", out var escape));
        Assert.Equal("Escape", escape.Key);
        Assert.True(KeyGestureParser.TryParse("=", out var equalsGesture));
        Assert.Equal("OemPlus", equalsGesture.Key);

        var disabled = Keymap.Create(new KeymapDocument
        {
            ExtendsDefaults = true,
            Gestures = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                [CommandIds.Stop] = [],
            },
        });
        Assert.Null(disabled.Resolve("S", GestureModifiers.None));

        Assert.Null(JsonKeymapDocumentSerializer.Deserialize("{ malformed"));
    }

    [Fact]
    public async Task PlaybackCoordinator_OpenAndABRepeat_LoopsBackToPointA()
    {
        var bus = new InMemoryMediaEventBus();
        var events = new List<PlaybackState>();
        using var sub = bus.Subscribe<PlaybackStateChangedEvent>(e => events.Add(e.Current));
        await using var engine = new PlaybackCoordinator(bus);

        var media = MediaItem.FromPath(@"C:\Videos\demo.mkv", MediaType.Video, TimeSpan.FromMinutes(2));
        await engine.OpenAsync(media);

        Assert.True(engine.TrySetABRepeat(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)));
        engine.AdvancePosition(TimeSpan.FromSeconds(21));

        Assert.Equal(TimeSpan.FromSeconds(10), engine.Position);
        Assert.Equal([PlaybackState.Opening, PlaybackState.Playing], events);
    }

    [Fact]
    public async Task PlaybackCoordinator_StepFrame_ClampsAtDurationAndCompletes()
    {
        var bus = new InMemoryMediaEventBus();
        await using var engine = new PlaybackCoordinator(bus);

        var media = MediaItem.FromPath(@"C:\Videos\short.mkv", MediaType.Video, TimeSpan.FromMilliseconds(50));
        await engine.OpenAsync(media);

        engine.StepFrame();
        engine.StepFrame();

        Assert.Equal(media.Duration, engine.Position);
        Assert.Equal(PlaybackState.Completed, engine.State);

        engine.StepFrame();
        Assert.Equal(media.Duration, engine.Position);
    }

    [Fact]
    public async Task PlaybackCoordinator_ChapterAndTitleNavigation_StaysWithinBounds()
    {
        var bus = new InMemoryMediaEventBus();
        await using var engine = new PlaybackCoordinator(bus);

        engine.NextChapter();
        Assert.Equal(-1, engine.CurrentChapter);

        var media = MediaItem.FromPath(@"C:\Videos\demo.mkv", MediaType.Video, TimeSpan.FromMinutes(2)) with
        {
            Chapters =
            [
                new ChapterMarker(0, "Intro", TimeSpan.Zero, TimeSpan.FromMinutes(1)),
                new ChapterMarker(1, "Main", TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2)),
            ],
        };
        await engine.OpenAsync(media);

        Assert.Equal(2, engine.GetChapters().Count);
        Assert.Equal(0, engine.CurrentChapter);

        engine.NextChapter();
        engine.NextChapter();
        Assert.Equal(1, engine.CurrentChapter);

        engine.SetChapter(99);
        engine.SetChapter(-1);
        Assert.Equal(1, engine.CurrentChapter);

        engine.PreviousChapter();
        engine.PreviousChapter();
        Assert.Equal(0, engine.CurrentChapter);

        engine.SetTitle(0);
        Assert.Equal(0, engine.CurrentTitle);
        engine.SetTitle(5);
        Assert.Equal(0, engine.CurrentTitle);
    }

    [Fact]
    public void ParametricEqualizer_PositiveBoost_AutoAttenuatesPreAmpToPreventClipping()
    {
        var eq = new ParametricEqualizer();
        eq.ApplyEqualizerPreset(new EqualizerPreset("SubBoost", 2.0, [9, 6, 3, 0, 0, 0, 0, 0, 0, 0]));

        Assert.Equal(-9.0, eq.ActivePreset.PreAmpDb);
    }

    [Fact]
    public void VideoPipelinePolicy_HardwareDecodeFailures_DegradeGracefullyToSoftware()
    {
        var video = new VideoPipelinePolicy();
        Assert.Equal(HardwareDecodeMode.DXVA2, video.ReportHardwareDecodeFailure());
        Assert.Equal(HardwareDecodeMode.SoftwareOnly, video.ReportHardwareDecodeFailure());
    }

    [Fact]
    public void PlaybackQueueManager_Shuffle_KeepsCurrentTrackFirst()
    {
        var queue = new PlaybackQueueManager();
        var items = Enumerable.Range(1, 5)
            .Select(i => MediaItem.FromPath($@"C:\Music\track{i}.flac", MediaType.Audio))
            .ToArray();

        queue.Load(items);
        var current = queue.Current;
        queue.SetShuffle(true, new Random(42));

        Assert.Equal(current, queue.Current);
    }

    [Theory]
    [InlineData("https://stream.example.com/live.m3u8", true)]
    [InlineData("rtsp://camera.local/stream", true)]
    [InlineData("udp://@:1234", true)]
    [InlineData("rtp://@239.255.1.1:5004", true)]
    [InlineData("rtmp://live.example.com/app/key", true)]
    [InlineData("srt://192.168.1.50:9000", true)]
    [InlineData("mms://media.example.com/radio", true)]
    [InlineData("stream.example.com/live.m3u8", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///etc/passwd", false)]
    public void StreamUrlValidator_EnforcesSafeSchemes(string url, bool expectedValid)
    {
        var result = StreamUrlValidator.ValidateRemoteStreamUri(url);
        Assert.Equal(expectedValid, result.IsSuccess);
    }

    [Fact]
    public void StreamUrlValidator_PreservesVlcBindMrlSyntax()
    {
        var res = StreamUrlValidator.ValidateRemoteStreamMrl("  udp://@:1234  ");
        Assert.True(res.IsSuccess);
        Assert.Equal("udp://@:1234", res.Value.LibVlcMrl);
    }

    [Fact]
    public async Task YtDlpStreamResolver_ExtractsYouTubeTitleAndPlayableUrl_WithFallbackClient()
    {
        var calls = 0;
        var resolver = new YtDlpStreamResolver(
            locateExecutable: () => "yt-dlp.exe",
            runProcess: (_, args, _) =>
            {
                calls++;
                if (calls == 1)
                {
                    Assert.DoesNotContain("android_vr", string.Join(' ', args));
                    return Task.FromResult((1, string.Empty, "ERROR: n challenge failed"));
                }

                Assert.Contains("android_vr", string.Join(' ', args));
                return Task.FromResult((0, "Winterland Update\nhttps://cdn.example.com/videoplayback.mp4\n", string.Empty));
            });

        var parsed = StreamUrlValidator.ValidateRemoteStreamMrl("youtu.be/Aa9--PVIrAA");
        Assert.True(parsed.IsSuccess);
        Assert.True(resolver.IsExtractorCandidate(parsed.Value.ParsedUri));
        Assert.False(resolver.IsExtractorCandidate(new Uri("https://example.com/movie.mp4")));

        var resolved = await resolver.ResolvePlayableStreamAsync(parsed.Value.ParsedUri, parsed.Value.LibVlcMrl);
        Assert.True(resolved.IsSuccess);
        Assert.Equal(2, calls);
        Assert.True(resolved.Value.ResolvedByExternalTool);
        Assert.Equal("Winterland Update", resolved.Value.DisplayTitle);
        Assert.Equal("https://cdn.example.com/videoplayback.mp4", resolved.Value.StreamMrl);
    }

    [Fact]
    public async Task YtDlpStreamResolver_ReturnsClearError_WhenYtDlpMissingForYouTube()
    {
        var resolver = new YtDlpStreamResolver(locateExecutable: () => string.Empty);
        var uri = new Uri("https://youtu.be/Aa9--PVIrAA");

        var resolved = await resolver.ResolvePlayableStreamAsync(uri, uri.AbsoluteUri);
        Assert.True(resolved.IsFailure);
        Assert.Equal(FrogPlayer.Core.Results.MediaErrorCode.NotFound, resolved.Error.Code);
        Assert.Contains("yt-dlp", resolved.Error.Message);
    }

    [Fact]
    public async Task YtDlpStreamResolver_ParsesFullQualityMatrix_AutoSelectsBySpeed_AndExcludesMissingResolutions()
    {
        const string sampleJson = """
        {
          "title": "Demo 4K Wildlife",
          "duration": 125.0,
          "formats": [
            { "format_id": "140", "ext": "m4a", "vcodec": "none", "acodec": "mp4a.40.2", "abr": 128, "filesize": 2000000, "protocol": "https", "url": "https://cdn.example.com/audio.m4a" },
            { "format_id": "160", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 144, "fps": 30, "filesize": 1500000, "protocol": "https", "url": "https://cdn.example.com/144.mp4" },
            { "format_id": "18", "ext": "mp4", "vcodec": "avc1", "acodec": "mp4a.40.2", "height": 360, "fps": 30, "filesize": 8000000, "protocol": "https", "url": "https://cdn.example.com/360.mp4" },
            { "format_id": "136", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 720, "fps": 60, "filesize": 28000000, "protocol": "https", "url": "https://cdn.example.com/720.mp4" },
            { "format_id": "137", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "height": 1080, "fps": 60, "filesize": 55000000, "protocol": "https", "url": "https://cdn.example.com/1080.mp4" },
            { "format_id": "313", "ext": "webm", "vcodec": "vp9", "acodec": "none", "height": 2160, "fps": 60, "filesize": 140000000, "protocol": "https", "url": "https://cdn.example.com/2160.webm" }
          ]
        }
        """;

        var resolver = new YtDlpStreamResolver(
            locateExecutable: () => "yt-dlp.exe",
            runProcess: (_, _, _) => Task.FromResult((0, sampleJson, string.Empty)));

        var uri = new Uri("https://youtu.be/Aa9--PVIrAA");

        // Slow network (2 Mbps) -> Auto chooses 360p muxed
        var slow = await resolver.AnalyzeStreamAsync(uri, uri.AbsoluteUri, "Auto", measuredSpeedMbps: 2.0);
        Assert.True(slow.IsSuccess);
        Assert.Contains("360p", slow.Value.SelectedQualityLabel);
        Assert.Null(slow.Value.AudioSlaveMrl);
        Assert.Equal(ExpectedSampleQualityKeys, slow.Value.QualityOptions!.Select(q => q.Key).ToArray());
        // 480p and 1440p were absent from source and must NOT appear!
        Assert.DoesNotContain(slow.Value.QualityOptions!, q => q.Key is "480p" or "1440p");
        Assert.NotEmpty(slow.Value.AudioOnlyOptions!);

        // Fast network (18 Mbps) -> Auto picks 1080p Full HD paired with audio slave URL + combined estimated bytes
        var fast = await resolver.AnalyzeStreamAsync(uri, uri.AbsoluteUri, "Auto", measuredSpeedMbps: 18.0);
        Assert.True(fast.IsSuccess);
        Assert.Contains("1080p Full HD", fast.Value.SelectedQualityLabel);
        Assert.Equal("https://cdn.example.com/audio.m4a", fast.Value.AudioSlaveMrl);
        var opt1080 = fast.Value.QualityOptions!.First(q => q.Key == "1080p");
        Assert.Equal(57_000_000, opt1080.EstimatedBytes);
    }

    [Fact]
    public void LibVlcDecoderOptionMapper_MapsHardwareAndAudioOutputProfiles()
    {
        Assert.Equal([":avcodec-hw=d3d11va"], LibVlcDecoderOptionMapper.BuildDecoderOptions(true, "Auto (D3D11VA)"));
        Assert.Equal([":avcodec-hw=dxva2"], LibVlcDecoderOptionMapper.BuildDecoderOptions(true, "DXVA2 (Legacy GPU)"));
        Assert.Equal([":avcodec-hw=d3d11va", ":avcodec-fast"], LibVlcDecoderOptionMapper.BuildDecoderOptions(true, "Direct3D11 Zero-Copy"));
        Assert.Equal([":avcodec-hw=none"], LibVlcDecoderOptionMapper.BuildDecoderOptions(true, "Software (FFmpeg CPU)"));
        Assert.Equal([":avcodec-hw=none"], LibVlcDecoderOptionMapper.BuildDecoderOptions(false, "Direct3D11 Zero-Copy"));

        Assert.Null(LibVlcDecoderOptionMapper.ResolveAudioOutputOption("Auto"));
        Assert.Equal(":aout=mmdevice", LibVlcDecoderOptionMapper.ResolveAudioOutputOption("MMDevice (WASAPI)"));
        Assert.Equal(":aout=directsound", LibVlcDecoderOptionMapper.ResolveAudioOutputOption("DirectSound"));
        Assert.Equal(":aout=waveout", LibVlcDecoderOptionMapper.ResolveAudioOutputOption("WaveOut"));
    }

    [Fact]
    public void AppSettings_LegacyJsonPreservesLavDefaults()
    {
        const string legacyJson = """{ "Theme": "FrogDark", "EnableHardwareDecoding": true }""";
        var deserialized = JsonSerializer.Deserialize<AppSettings>(legacyJson);

        Assert.NotNull(deserialized);
        Assert.Equal("FrogDark", deserialized.Theme);
        Assert.Equal("Auto (D3D11VA)", deserialized.HardwareDecoderProfile);
        Assert.Equal("Auto", deserialized.AudioOutputEngine);
        Assert.False(deserialized.EnableDynamicRangeNormalizer);
        Assert.Equal("Off", deserialized.DefaultDeinterlace);
    }

    [Fact]
    public void LibVlcErrorFormatter_ReplacesRawDemuxPeekErrorsAndDetectsNoise()
    {
        Assert.True(LibVlcErrorFormatter.IsSecondaryDemuxProbeNoise("mjpeg", "cannot peek"));
        Assert.True(LibVlcErrorFormatter.IsSecondaryDemuxProbeNoise("ps", "cannot peek"));
        Assert.False(LibVlcErrorFormatter.IsSecondaryDemuxProbeNoise("mp4", "MP4 plugin discarded (no moov box)"));

        var msg = LibVlcErrorFormatter.FormatFriendlyError("clip.mp4", "mjpeg: cannot peek");
        Assert.DoesNotContain("mjpeg", msg);
        Assert.Contains("incomplete, empty, or damaged", msg);

        Assert.Equal(MediaType.Video, FrogPlayer.Core.Events.MediaFileExtensions.ClassifyExtension("clip.m2ts"));
        Assert.Equal(MediaType.Audio, FrogPlayer.Core.Events.MediaFileExtensions.ClassifyExtension("song.aiff"));
    }

    [Fact]
    public void ParametricEqualizer_ContainsAllVlcAndFrogPresetsWithSafeHeadroom()
    {
        Assert.True(ParametricEqualizer.BuiltInPresets.Count >= 25);
        Assert.Equal(10, ParametricEqualizer.VlcBandFrequenciesHz.Length);
        Assert.Equal(10, ParametricEqualizer.IsoBandFrequenciesHz.Length);

        string[] expectedVlcPresets =
        [
            "Flat", "Classical", "Club", "Dance", "Full Bass", "Full Bass & Treble",
            "Full Treble", "Headphones", "Large Hall", "Live", "Party", "Pop",
            "Reggae", "Rock", "Ska", "Soft", "Soft Rock", "Techno",
        ];

        var eq = new ParametricEqualizer();
        foreach (var name in expectedVlcPresets)
        {
            Assert.True(ParametricEqualizer.BuiltInPresets.TryGetValue(name, out var preset), $"Missing preset: {name}");
            Assert.Equal(10, preset!.BandGainsDb.Count);
            eq.ApplyEqualizerPreset(preset);
            Assert.True(eq.ActivePreset.BandGainsDb.Max() + eq.ActivePreset.PreAmpDb <= 0.0001,
                $"Preset '{name}' could clip above 0 dBFS.");
        }
    }

    [Fact]
    public void VideoPipelinePolicy_MapsExpandedVlcStylizeEffects()
    {
        Assert.Equal("gradfun", VideoPipelinePolicy.ToStylizeFilterName(VideoStylizeEffect.GradfunDeband));
        Assert.Equal("motionblur", VideoPipelinePolicy.ToStylizeFilterName(VideoStylizeEffect.MotionBlur));
        Assert.Equal("grain", VideoPipelinePolicy.ToStylizeFilterName(VideoStylizeEffect.FilmGrain));
        Assert.Equal("ripple", VideoPipelinePolicy.ToStylizeFilterName(VideoStylizeEffect.Ripple));
        Assert.Equal("psychedelic", VideoPipelinePolicy.ToStylizeFilterName(VideoStylizeEffect.Psychedelic));
    }

    [Fact]
    public void LibVlcDecoderOptionMapper_MapsCinemaAndImaxAudioProfilesAndLargeFileCache()
    {
        var autoOpts = LibVlcDecoderOptionMapper.BuildCinemaAudioOptions(
            LibVlcDecoderOptionMapper.DefaultCinemaAudioMode,
            out var autoBoost);
        Assert.False(autoBoost);
        Assert.Contains(":mmdevice-passthrough=0", autoOpts);
        Assert.Contains(":audio-resampler=soxr", autoOpts);
        Assert.Contains(":audio-time-stretch", autoOpts);
        Assert.Contains(":avcodec-threads=0", autoOpts);

        var boostOpts = LibVlcDecoderOptionMapper.BuildCinemaAudioOptions(
            LibVlcDecoderOptionMapper.CinemaDialogueBoostMode,
            out var dialogueBoost);
        Assert.True(dialogueBoost);
        Assert.Contains(":mmdevice-passthrough=0", boostOpts);
        Assert.Contains(":force-dolby-surround=1", boostOpts);
        Assert.Contains(":audio-resampler=soxr", boostOpts);

        var spdifOpts = LibVlcDecoderOptionMapper.BuildCinemaAudioOptions(
            LibVlcDecoderOptionMapper.PassthroughStandardMode,
            out var spdifBoost);
        Assert.False(spdifBoost);
        Assert.Contains(":mmdevice-passthrough=1", spdifOpts);

        var hdOpts = LibVlcDecoderOptionMapper.BuildCinemaAudioOptions(
            LibVlcDecoderOptionMapper.PassthroughHdMode,
            out var hdBoost);
        Assert.False(hdBoost);
        Assert.Contains(":mmdevice-passthrough=2", hdOpts);

        // Large 4K/IMAX remux (>= 1 GiB) bumps file cache automatically to >= 1500 ms.
        Assert.Equal(1000, LibVlcDecoderOptionMapper.ResolveEffectiveFileCachingMs(1000, 50_000_000));
        Assert.Equal(1500, LibVlcDecoderOptionMapper.ResolveEffectiveFileCachingMs(300, 2L * 1024 * 1024 * 1024));
        Assert.Equal(3000, LibVlcDecoderOptionMapper.ResolveEffectiveFileCachingMs(3000, 20L * 1024 * 1024 * 1024));

        var legacy = JsonSerializer.Deserialize<AppSettings>("""{ "Theme": "FrogCobalt" }""");
        Assert.NotNull(legacy);
        Assert.Equal(LibVlcDecoderOptionMapper.DefaultCinemaAudioMode, legacy.CinemaAudioMode);
        Assert.Equal(1000, legacy.FileCachingMs);
    }
}

