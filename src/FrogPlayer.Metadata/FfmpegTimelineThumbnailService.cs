using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FrogPlayer.Core.Results;
using FrogPlayer.Infrastructure.Processes;

namespace FrogPlayer.Metadata;

public interface ITimelineThumbnailService
{
    Task<Result<string, MediaError>> GetThumbnailAsync(
        string mediaPath,
        TimeSpan position,
        CancellationToken cancellationToken = default);

    Task<Result<string, MediaError>> GenerateThumbnailContactSheetAsync(
        string mediaPath,
        string outputPath,
        TimeSpan mediaDuration,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Builds FFmpeg arguments for 4x4 thumbnail contact sheets (MPC-HC / K-Lite style).
/// </summary>
public static class FfmpegContactSheetCommandBuilder
{
    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputPath, TimeSpan mediaDuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var intervalSec = mediaDuration.TotalSeconds >= 16.0
            ? Math.Max(1.0, mediaDuration.TotalSeconds / 16.0)
            : 1.0;

        var filterGraph = mediaDuration.TotalSeconds >= 4.0
            ? string.Create(CultureInfo.InvariantCulture, $"fps=1/{intervalSec:0.###},scale=320:-1:flags=lanczos,tile=4x4:padding=6:margin=6:color=#0B0F17")
            : "thumbnail=n=16,scale=320:-1:flags=lanczos,tile=4x4:padding=6:margin=6:color=#0B0F17";

        return
        [
            "-hide_banner",
            "-loglevel", "error",
            "-nostdin",
            "-i", Path.GetFullPath(inputPath),
            "-map", "0:v:0",
            "-frames:v", "1",
            "-vf", filterGraph,
            "-an",
            "-sn",
            "-dn",
            "-y",
            Path.GetFullPath(outputPath),
        ];
    }
}

public sealed class FfmpegTimelineThumbnailService : ITimelineThumbnailService
{
    private static readonly TimeSpan CacheBucketSize = TimeSpan.FromSeconds(5);
    private static readonly SemaphoreSlim GenerationGate = new(1, 1);
    private readonly IFfmpegProcessRunner _processRunner;
    private readonly string _cacheDirectory;
    private readonly string _cacheFilePath;
    private string? _cachedKey;

    public FfmpegTimelineThumbnailService(IFfmpegProcessRunner processRunner, string? cacheDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(processRunner);

        _processRunner = processRunner;
        _cacheDirectory = Path.GetFullPath(cacheDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer",
            "TimelineThumbnails"));
        _cacheFilePath = Path.Combine(_cacheDirectory, "preview.jpg");
    }

    public async Task<Result<string, MediaError>> GetThumbnailAsync(
        string mediaPath,
        TimeSpan position,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaPath);
        if (position < TimeSpan.Zero)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Thumbnail position cannot be negative."));
        }

        string fullMediaPath;
        try
        {
            fullMediaPath = Path.GetFullPath(mediaPath);
        }
        catch (ArgumentException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Media path is invalid.", ex));
        }
        catch (NotSupportedException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Media path is invalid.", ex));
        }
        catch (PathTooLongException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Media path is invalid.", ex));
        }

        if (!File.Exists(fullMediaPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.NotFound, "Timeline previews require an existing local media file."));
        }

        var bucketSeconds = Math.Floor(position.TotalSeconds / CacheBucketSize.TotalSeconds) * CacheBucketSize.TotalSeconds;
        string mediaKey;
        try
        {
            mediaKey = CreateMediaKey(fullMediaPath);
        }
        catch (IOException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, "Media file could not be inspected for thumbnail caching.", ex));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, "Media file could not be inspected for thumbnail caching.", ex));
        }

        var cacheKey = $"{mediaKey}:{bucketSeconds.ToString("0", CultureInfo.InvariantCulture)}";

        try
        {
            await GenerationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return CancelledResult();
        }

        try
        {
            if (string.Equals(_cachedKey, cacheKey, StringComparison.Ordinal) &&
                File.Exists(_cacheFilePath) &&
                new FileInfo(_cacheFilePath).Length > 0)
            {
                return Result.Success<string, MediaError>(_cacheFilePath);
            }

            Directory.CreateDirectory(_cacheDirectory);
            var arguments = new[]
            {
                "-hide_banner",
                "-loglevel", "error",
                "-nostdin",
                "-ss", bucketSeconds.ToString("0", CultureInfo.InvariantCulture),
                "-i", fullMediaPath,
                "-map", "0:v:0",
                "-frames:v", "1",
                "-vf", "scale=240:135:force_original_aspect_ratio=decrease",
                "-an",
                "-sn",
                "-dn",
                "-q:v", "4",
                "-y",
                _cacheFilePath,
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var execution = await _processRunner.RunAsync(
                "ffmpeg",
                arguments,
                cancellationToken: timeout.Token).ConfigureAwait(false);

            if (execution.IsFailure)
            {
                if (execution.Error.Code == MediaErrorCode.Cancelled &&
                    timeout.IsCancellationRequested &&
                    !cancellationToken.IsCancellationRequested)
                {
                    return Result.Failure<string, MediaError>(
                        new MediaError(MediaErrorCode.ProcessFailed, "Timeline thumbnail extraction timed out."));
                }

                return Result.Failure<string, MediaError>(execution.Error);
            }

            if (execution.Value.ExitCode != 0 ||
                !File.Exists(_cacheFilePath) ||
                new FileInfo(_cacheFilePath).Length == 0)
            {
                return Result.Failure<string, MediaError>(
                    new MediaError(MediaErrorCode.ProcessFailed, "FFmpeg did not produce a timeline thumbnail."));
            }

            _cachedKey = cacheKey;
            return Result.Success<string, MediaError>(_cacheFilePath);
        }
        catch (OperationCanceledException)
        {
            return CancelledResult();
        }
        catch (IOException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, "Timeline thumbnail file access failed.", ex));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, "Timeline thumbnail cache is not accessible.", ex));
        }
        finally
        {
            GenerationGate.Release();
        }
    }

    private static string CreateMediaKey(string mediaPath)
    {
        var info = new FileInfo(mediaPath);
        var value = string.Create(
            CultureInfo.InvariantCulture,
            $"{mediaPath}\n{info.Length}\n{info.LastWriteTimeUtc.Ticks}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }

    private static Result<string, MediaError> CancelledResult() =>
        Result.Failure<string, MediaError>(new MediaError(MediaErrorCode.Cancelled, "Thumbnail request cancelled."));

    public async Task<Result<string, MediaError>> GenerateThumbnailContactSheetAsync(
        string mediaPath,
        string outputPath,
        TimeSpan mediaDuration,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mediaPath) || !File.Exists(mediaPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.NotFound, "Contact sheets require a local video file."));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Output file path cannot be empty."));
        }

        var fullOutput = Path.GetFullPath(outputPath);
        var outDir = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        var arguments = FfmpegContactSheetCommandBuilder.BuildArguments(mediaPath, fullOutput, mediaDuration);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));

        var execution = await _processRunner.RunAsync(
            "ffmpeg",
            arguments,
            cancellationToken: timeout.Token).ConfigureAwait(false);

        if (execution.IsFailure)
        {
            return Result.Failure<string, MediaError>(execution.Error);
        }

        if (execution.Value.ExitCode != 0 || !File.Exists(fullOutput) || new FileInfo(fullOutput).Length == 0)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"FFmpeg contact sheet failed: {execution.Value.StandardError}"));
        }

        return Result.Success<string, MediaError>(fullOutput);
    }

}
