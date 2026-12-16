using System.Security.Cryptography;
using System.Text;
using FrogPlayer.Core.Results;
using FrogPlayer.Domain.Media;
using FrogPlayer.Infrastructure.Processes;

namespace FrogPlayer.Metadata;

public sealed class FfprobeMetadataExtractor : IMetadataExtractor
{
    private readonly IFfmpegProcessRunner _processRunner;
    private readonly string _ffprobeExecutable;

    public FfprobeMetadataExtractor(IFfmpegProcessRunner processRunner, string ffprobeExecutable = "ffprobe")
    {
        ArgumentNullException.ThrowIfNull(processRunner);
        ArgumentException.ThrowIfNullOrWhiteSpace(ffprobeExecutable);
        _processRunner = processRunner;
        _ffprobeExecutable = ffprobeExecutable;
    }

    public async Task<Result<MediaMetadata, MediaError>> ExtractAsync(string mediaPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            return Result.Failure<MediaMetadata, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Media path cannot be empty."));
        }

        var fullPath = Path.GetFullPath(mediaPath);
        if (!File.Exists(fullPath))
        {
            return Result.Failure<MediaMetadata, MediaError>(
                new MediaError(MediaErrorCode.NotFound, $"File not found: '{fullPath}'."));
        }

        string[] args =
        [
            "-v", "quiet",
            "-print_format", "json",
            "-show_format",
            "-show_streams",
            fullPath,
        ];

        var runResult = await _processRunner.RunAsync(_ffprobeExecutable, args, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (runResult.IsFailure)
        {
            return Result.Failure<MediaMetadata, MediaError>(runResult.Error);
        }

        if (runResult.Value.ExitCode != 0)
        {
            return Result.Failure<MediaMetadata, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"ffprobe exited with code {runResult.Value.ExitCode}: {runResult.Value.StandardError}"));
        }

        return FfprobeMetadataParser.ParseJson(runResult.Value.StandardOutput);
    }
}

public static class CoverArtCachePolicy
{
    public static Result<string, MediaError> GetCacheFilePath(string cacheRoot, string sourceKey, string extension = ".jpg")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(sourceKey));
        var fileName = Convert.ToHexString(hashBytes).ToLowerInvariant() + extension;
        return PathSanitizer.ResolveInsideRoot(cacheRoot, fileName);
    }
}
