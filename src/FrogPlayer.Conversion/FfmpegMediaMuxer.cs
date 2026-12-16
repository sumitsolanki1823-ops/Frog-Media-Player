using FrogPlayer.Core.Abstractions;
using FrogPlayer.Core.Results;
using FrogPlayer.Infrastructure.Processes;

namespace FrogPlayer.Conversion;

public sealed class FfmpegMediaMuxer : IMediaStreamMuxer
{
    private readonly IFfmpegProcessRunner _runner;

    public FfmpegMediaMuxer(IFfmpegProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Result<string, MediaError>> MuxVideoAndAudioAsync(
        string videoInputPath,
        string audioInputPath,
        string outputFilePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoInputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(audioInputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFilePath);

        if (!File.Exists(videoInputPath) || !File.Exists(audioInputPath))
        {
            return Result.Failure<string, MediaError>(new MediaError(MediaErrorCode.NotFound, "Temporary video or audio track file is missing."));
        }

        var args = new[]
        {
            "-y",
            "-hide_banner",
            "-i", videoInputPath,
            "-i", audioInputPath,
            "-c:v", "copy",
            "-c:a", "aac",
            "-movflags", "+faststart",
            outputFilePath,
        };

        // If container is WebM or compatible M4A audio with MP4, try fast lossless copy first.
        var ext = Path.GetExtension(outputFilePath).ToLowerInvariant();
        if (ext == ".mp4" || ext == ".mkv" || ext == ".webm")
        {
            args[9] = "copy";
        }

        var ffmpegExe = FfmpegExecutableLocator.Resolve("ffmpeg");
        var result = await _runner.RunAsync(ffmpegExe, args, null, cancellationToken).ConfigureAwait(false);
        if ((result.IsFailure || result.Value.ExitCode != 0) && ext == ".mp4" && args[9] == "copy")
        {
            // Fallback: copy video, re-encode incompatible audio codec (e.g. opus into mp4) to AAC cleanly.
            var fallbackArgs = new[]
            {
                "-y", "-hide_banner",
                "-i", videoInputPath,
                "-i", audioInputPath,
                "-c:v", "copy",
                "-c:a", "aac",
                "-b:a", "192k",
                "-movflags", "+faststart",
                outputFilePath,
            };
            result = await _runner.RunAsync(ffmpegExe, fallbackArgs, null, cancellationToken).ConfigureAwait(false);
        }

        if (result.IsFailure)
        {
            return Result.Failure<string, MediaError>(result.Error);
        }

        return result.Value.ExitCode == 0
            ? Result.Success<string, MediaError>(outputFilePath)
            : Result.Failure<string, MediaError>(new MediaError(MediaErrorCode.ProcessFailed, $"FFmpeg mux failed with exit code {result.Value.ExitCode}."));
    }

    public async Task<Result<string, MediaError>> ConvertAudioToMp3Async(
        string audioInputPath,
        string outputFilePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audioInputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFilePath);

        if (!File.Exists(audioInputPath))
        {
            return Result.Failure<string, MediaError>(new MediaError(MediaErrorCode.NotFound, "Temporary audio input file is missing."));
        }

        var args = new[]
        {
            "-y",
            "-hide_banner",
            "-i", audioInputPath,
            "-vn",
            "-c:a", "libmp3lame",
            "-b:a", "320k",
            outputFilePath,
        };

        var result = await _runner.RunAsync(FfmpegExecutableLocator.Resolve("ffmpeg"), args, null, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Result.Failure<string, MediaError>(result.Error);
        }

        return result.Value.ExitCode == 0
            ? Result.Success<string, MediaError>(outputFilePath)
            : Result.Failure<string, MediaError>(new MediaError(MediaErrorCode.ProcessFailed, $"FFmpeg MP3 conversion failed with exit code {result.Value.ExitCode}."));
    }
}
