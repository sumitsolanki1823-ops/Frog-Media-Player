using FrogPlayer.Conversion;
using FrogPlayer.Metadata;
using FrogPlayer.Subtitles;
using Xunit;

namespace FrogPlayer.MediaTests;

public sealed class SubtitleAndMediaPipelineTests
{
    [Fact]
    public void SrtParser_HandlesBomScriptSanitizationAndBinarySearch()
    {
        const string srt = "\uFEFF1\r\n00:00:01,000 --> 00:00:03,500\r\nHello <script>alert(1)</script>Frog!\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,000\r\nSecond line";
        var parser = new SrtSubtitleParser();
        var cues = parser.Parse(srt);

        Assert.Equal(2, cues.Count);
        Assert.Equal("Hello Frog!", cues[0].Text);

        var active = SubtitleSynchronizer.GetActiveCues(cues, TimeSpan.FromSeconds(2), TimeSpan.Zero);
        Assert.Single(active);
        Assert.Equal("Hello Frog!", active[0].Text);

        var index = new SubtitleCueIndex(cues);
        Span<FrogPlayer.Domain.Playback.SubtitleCue> buffer = new FrogPlayer.Domain.Playback.SubtitleCue[4];
        var count = index.GetActiveCues(TimeSpan.FromSeconds(2), TimeSpan.Zero, buffer);
        Assert.Equal(1, count);
        Assert.Equal("Hello Frog!", buffer[0].Text);
    }

    [Fact]
    public void AssParser_StripsOverrideTags()
    {
        const string ass = "[Events]\nDialogue: 0,0:00:01.00,0:00:04.50,Default,,0,0,0,,{\\an8\\pos(100,50)}Top Title\\NLine Two";
        var cues = new AssSubtitleParser().Parse(ass);

        Assert.Single(cues);
        Assert.Equal("Top Title\nLine Two", cues[0].Text);
    }

    [Fact]
    public void MicroDvdParser_ConvertsFramesAtDefaultFpsAndExpandsLineBreaks()
    {
        const string sub = "{0}{50}First line\n{75}{100}{y:i}Second|Line";
        var cues = new MicroDvdSubtitleParser().Parse(sub);

        Assert.Equal(2, cues.Count);
        Assert.Equal(TimeSpan.Zero, cues[0].Start);
        Assert.Equal(TimeSpan.FromSeconds(2), cues[0].End);
        Assert.Equal("First line", cues[0].Text);
        Assert.Equal(TimeSpan.FromSeconds(3), cues[1].Start);
        Assert.Equal(TimeSpan.FromSeconds(4), cues[1].End);
        Assert.Equal("Second\nLine", cues[1].Text);
    }

    [Fact]
    public void MicroDvdParser_HonorsHeaderFpsAndSkipsMalformedLines()
    {
        const string sub = "{1}{1}30\nnot a cue\n{0}{30}At thirty fps\n{40}{20}Backwards";
        var cues = new MicroDvdSubtitleParser().Parse(sub);

        Assert.Single(cues);
        Assert.Equal(TimeSpan.Zero, cues[0].Start);
        Assert.Equal(TimeSpan.FromSeconds(1), cues[0].End);
        Assert.Equal("At thirty fps", cues[0].Text);
    }

    [Theory]
    [InlineData("movie.srt", true, true)]
    [InlineData("movie.SUB", true, true)]
    [InlineData("movie.sup", true, false)]
    [InlineData("movie.idx", true, false)]
    [InlineData("movie.mkv", false, false)]
    public void SubtitleFormats_ClassifiesNativeAndParsedFormats(string path, bool native, bool parsed)
    {
        Assert.Equal(native, SubtitleFormats.IsSupported(path));
        Assert.Equal(parsed, SubtitleFormats.IsParsed(path));
    }

    [Fact]
    public void SubtitleFormats_WarnsWhenVobSubIndexHasNoCompanion()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FrogPlayerSubtitleTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var index = Path.Combine(directory, "movie.idx");
            File.WriteAllText(index, "VobSub index placeholder");

            var warning = SubtitleFormats.GetLoadWarning(index);
            Assert.NotNull(warning);
            Assert.Contains("movie.sub", warning, StringComparison.Ordinal);

            File.WriteAllText(Path.ChangeExtension(index, ".sub"), "VobSub payload placeholder");
            Assert.Null(SubtitleFormats.GetLoadWarning(index));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FfmpegCommandBuilder_And_ProgressParser_WorkDeterministically()
    {
        var preset = new ConversionPreset("mp4-h264-web", ".mp4", "libx264", "aac", 20, "192k", true);
        var args = FfmpegCommandBuilder.BuildArguments(@"C:\in\clip.mkv", @"C:\out\clip.mp4", preset);

        Assert.Contains("-movflags", args);
        Assert.Contains("+faststart", args);

        var progressParser = new FfmpegProgressParser();
        Assert.Null(progressParser.FeedLine("out_time_us=5000000"));
        Assert.Null(progressParser.FeedLine("speed=2.5x"));
        var progress = progressParser.FeedLine("progress=continue");

        Assert.NotNull(progress);
        Assert.Equal(TimeSpan.FromSeconds(5), progress.ProcessedDuration);
        Assert.Equal(2.5, progress.SpeedMultiplier);
        Assert.False(progress.IsFinished);

        var legacyProgressParser = new FfmpegProgressParser();
        Assert.Null(legacyProgressParser.FeedLine("out_time_ms=5000000"));
        var legacyProgress = legacyProgressParser.FeedLine("progress=continue");

        Assert.NotNull(legacyProgress);
        Assert.Equal(TimeSpan.FromSeconds(5), legacyProgress.ProcessedDuration);
    }

    [Fact]
    public void FfprobeMetadataParser_ExtractsHdrAndStreams()
    {
        const string json = """
        {
          "format": { "tags": { "TITLE": "Frog Symphony", "artist": "Pond Orchestra" } },
          "streams": [
            { "codec_type": "video", "codec_name": "hevc", "width": 3840, "height": 2160, "avg_frame_rate": "60000/1001", "color_transfer": "smpte2084" },
            { "codec_type": "audio", "codec_name": "flac" }
          ]
        }
        """;

        var result = FfprobeMetadataParser.ParseJson(json);
        Assert.True(result.IsSuccess);
        Assert.Equal("Frog Symphony", result.Value.Title);
        Assert.Equal(3840, result.Value.Width);
        Assert.True(result.Value.IsHdr);
        Assert.Equal("flac", result.Value.AudioCodec);
    }
}
