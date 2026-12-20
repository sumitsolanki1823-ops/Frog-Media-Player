using FrogPlayer.Core.Results;
using FrogPlayer.Infrastructure.Processes;
using FrogPlayer.Metadata;
using Xunit;

namespace FrogPlayer.MediaTests;

public sealed class TimelineThumbnailTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogTimelineTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetThumbnailAsync_CachesWithinFiveSecondBucketAndUsesSafeArguments()
    {
        Directory.CreateDirectory(_tempDir);
        var mediaPath = Path.Combine(_tempDir, "media file.mkv");
        await File.WriteAllBytesAsync(mediaPath, [1, 2, 3]);
        var runner = new FakeFfmpegRunner();
        var service = new FfmpegTimelineThumbnailService(runner, Path.Combine(_tempDir, "cache"));

        var first = await service.GetThumbnailAsync(mediaPath, TimeSpan.FromSeconds(7));
        var second = await service.GetThumbnailAsync(mediaPath, TimeSpan.FromSeconds(9));

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value, second.Value);
        Assert.Equal(1, runner.RunCount);
        Assert.Contains(Path.GetFullPath(mediaPath), runner.LastArguments);
        var seekIndex = Array.IndexOf(runner.LastArguments, "-ss");
        Assert.Equal("5", runner.LastArguments[seekIndex + 1]);
        Assert.True(File.Exists(first.Value));
    }

    [Fact]
    public async Task GetThumbnailAsync_RejectsMissingMediaWithoutLaunchingFfmpeg()
    {
        Directory.CreateDirectory(_tempDir);
        var runner = new FakeFfmpegRunner();
        var service = new FfmpegTimelineThumbnailService(runner, Path.Combine(_tempDir, "cache"));

        var result = await service.GetThumbnailAsync(Path.Combine(_tempDir, "missing.mkv"), TimeSpan.FromSeconds(2));

        Assert.True(result.IsFailure);
        Assert.Equal(MediaErrorCode.NotFound, result.Error.Code);
        Assert.Equal(0, runner.RunCount);
    }

    [Fact]
    public async Task GenerateThumbnailContactSheet_InvokesFfmpegWithFourByFourTileFilter()
    {
        Directory.CreateDirectory(_tempDir);
        var mediaPath = Path.Combine(_tempDir, "movie.mkv");
        var outPath = Path.Combine(_tempDir, "sheet.png");
        await File.WriteAllBytesAsync(mediaPath, [0x1a, 0x45, 0xdf, 0xa3]);

        var runner = new FakeFfmpegRunner();
        var service = new FfmpegTimelineThumbnailService(runner, Path.Combine(_tempDir, "cache"));

        var result = await service.GenerateThumbnailContactSheetAsync(mediaPath, outPath, TimeSpan.FromSeconds(160));

        Assert.True(result.IsSuccess);
        Assert.Equal(Path.GetFullPath(outPath), result.Value);
        Assert.Equal(1, runner.RunCount);
        Assert.Contains(runner.LastArguments, a => a.Contains("tile=4x4", StringComparison.Ordinal) && a.Contains("fps=1/10", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class FakeFfmpegRunner : IFfmpegProcessRunner
    {
        public int RunCount { get; private set; }
        public string[] LastArguments { get; private set; } = [];

        public async Task<Result<ProcessExecutionResult, MediaError>> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            Action<string>? onProgressLine = null,
            CancellationToken cancellationToken = default)
        {
            RunCount++;
            LastArguments = arguments.ToArray();
            await File.WriteAllBytesAsync(arguments[^1], [0xff, 0xd8, 0xff], cancellationToken);
            return Result.Success<ProcessExecutionResult, MediaError>(
                new ProcessExecutionResult(0, string.Empty, string.Empty));
        }
    }
}
