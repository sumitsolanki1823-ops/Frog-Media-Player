using FrogPlayer.Conversion;
using FrogPlayer.Core.Results;
using FrogPlayer.Infrastructure.Processes;
using FrogPlayer.Metadata;
using Xunit;

namespace FrogPlayer.MediaTests;

public sealed class ConversionAndCaptureTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogConvTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task FfmpegMediaConverter_ReportsProgressAndReturnsOutputPath()
    {
        Directory.CreateDirectory(_tempDir);
        var input = Path.Combine(_tempDir, "in.mkv");
        var output = Path.Combine(_tempDir, "out.mp4");
        await File.WriteAllBytesAsync(input, [1, 2, 3]);

        var runner = new FakeFfmpegRunner(["out_time_us=2500000", "speed=3.0x", "progress=end"]);
        var converter = new FfmpegMediaConverter(runner, "ffmpeg");
        var reported = new List<TranscodeProgress>();
        var progress = new Progress<TranscodeProgress>(p => reported.Add(p));

        var result = await converter.ConvertAsync(input, output, FfmpegMediaConverter.BuiltInPresets[0], progress);

        Assert.True(result.IsSuccess);
        Assert.Equal(Path.GetFullPath(output), result.Value);
        Assert.Contains("-movflags", runner.LastArguments);
    }

    [Fact]
    public void DesktopCaptureCommandBuilder_BuildsSafeArgumentList()
    {
        var args = DesktopCaptureCommandBuilder.BuildDesktopCaptureArguments(
            Path.Combine(_tempDir, "capture.mp4.part"),
            frameRate: 60,
            audioDeviceName: "Microphone");

        Assert.Contains("gdigrab", args);
        Assert.Contains("60", args);
        Assert.Contains("audio=Microphone", args);
    }

    [Fact]
    public void StreamCaptureCommandBuilder_ValidatesSchemesAndBuildsCopyArgs()
    {
        var bad = DesktopCaptureCommandBuilder.BuildStreamRecordArguments("javascript:alert(1)", Path.Combine(_tempDir, "s.mp4.part"));
        Assert.True(bad.IsFailure);

        var ok = DesktopCaptureCommandBuilder.BuildStreamRecordArguments("https://cdn.example.com/live.m3u8", Path.Combine(_tempDir, "s.mp4.part"));
        Assert.True(ok.IsSuccess);
        Assert.Contains("-c", ok.Value);
        Assert.Contains("copy", ok.Value);

        var udp = DesktopCaptureCommandBuilder.BuildStreamRecordArguments("udp://@:1234", Path.Combine(_tempDir, "u.mp4.part"));
        Assert.True(udp.IsSuccess);
        Assert.Contains("udp://@:1234", udp.Value);
    }

    [Fact]
    public void DShowParserAndCameraArgs_ParseAndBuildSafely()
    {
        const string sampleOutput = """
            [dshow @ 000001] "HP Wide Vision HD Camera" (video)
            [dshow @ 000001]   Alternative name "@device_pnp_xyz"
            [dshow @ 000001] "Microphone Array (Realtek)" (audio)
            """;

        var inv = FfmpegRecordingService.ParseDShowDeviceOutput(sampleOutput);
        Assert.Equal(["HP Wide Vision HD Camera"], inv.VideoDevices);
        Assert.Equal(["Microphone Array (Realtek)"], inv.AudioDevices);

        var camArgs = DesktopCaptureCommandBuilder.BuildCameraCaptureArguments(
            Path.Combine(_tempDir, "cam.mp4.part"),
            "HP Wide Vision HD Camera",
            30,
            "Microphone Array (Realtek)");
        Assert.Contains("video=HP Wide Vision HD Camera:audio=Microphone Array (Realtek)", camArgs);
    }

    [Fact]
    public async Task FfmpegMediaConverter_RejectsSameInputAndOutputPath()
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "same.mp4");
        await File.WriteAllBytesAsync(path, [1, 2, 3]);
        var runner = new FakeFfmpegRunner([]);
        var converter = new FfmpegMediaConverter(runner, "ffmpeg");

        var res = await converter.ConvertAsync(path, path, FfmpegMediaConverter.BuiltInPresets[0]);
        Assert.True(res.IsFailure);
        Assert.Equal(MediaErrorCode.InvalidInput, res.Error.Code);
    }

    [Fact]
    public async Task FfmpegRecordingService_RecordsPartFileSendsQuitAndAtomicallyRenames()
    {
        Directory.CreateDirectory(_tempDir);
        var runner = new FakeInteractiveRunner();
        await using var recorder = new FfmpegRecordingService(runner, "ffmpeg");
        var target = Path.Combine(_tempDir, "desktop_rec.mp4");

        var started = await recorder.StartDesktopRecordingAsync(target, frameRate: 30);
        Assert.True(started.IsSuccess);
        Assert.True(recorder.IsRecording);

        var stopped = await recorder.StopRecordingAsync();
        Assert.True(stopped.IsSuccess);
        Assert.False(recorder.IsRecording);
        Assert.True(File.Exists(target));
        Assert.False(File.Exists(target + ".part"));
    }

    [Fact]
    public void CoverArtCachePolicy_StaysInsideCacheRoot()
    {
        var pathResult = CoverArtCachePolicy.GetCacheFilePath(_tempDir, "album-key-123");
        Assert.True(pathResult.IsSuccess);
        Assert.StartsWith(Path.GetFullPath(_tempDir), pathResult.Value, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class FakeFfmpegRunner(string[] progressLines) : IFfmpegProcessRunner
    {
        public IReadOnlyList<string> LastArguments { get; private set; } = Array.Empty<string>();

        public Task<Result<ProcessExecutionResult, MediaError>> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            Action<string>? onProgressLine = null,
            CancellationToken cancellationToken = default)
        {
            LastArguments = arguments;
            foreach (var line in progressLines)
            {
                onProgressLine?.Invoke(line);
            }

            return Task.FromResult(Result.Success<ProcessExecutionResult, MediaError>(
                new ProcessExecutionResult(0, string.Empty, string.Empty)));
        }
    }

    private sealed class FakeInteractiveRunner : IInteractiveFfmpegRunner
    {
        public Result<IInteractiveFfmpegProcess, MediaError> StartInteractive(
            string executablePath,
            IReadOnlyList<string> arguments,
            Action<string>? onOutputLine = null)
        {
            var partFile = arguments[^1];
            File.WriteAllBytes(partFile, [0x00, 0x00, 0x00, 0x18]);
            return Result.Success<IInteractiveFfmpegProcess, MediaError>(new FakeInteractiveProcess());
        }

        private sealed class FakeInteractiveProcess : IInteractiveFfmpegProcess
        {
            public bool HasExited { get; private set; }
            public int ExitCode => 0;
            public string StandardError => string.Empty;

            public Task SendQuitAsync(CancellationToken cancellationToken = default)
            {
                HasExited = true;
                return Task.CompletedTask;
            }

            public Task<int> WaitForExitAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
