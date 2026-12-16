using FrogPlayer.Core.Results;
using FrogPlayer.Infrastructure.Processes;

namespace FrogPlayer.Conversion;

public interface IMediaConverter
{
    Task<Result<string, MediaError>> ConvertAsync(
        string inputPath,
        string outputPath,
        ConversionPreset preset,
        IProgress<TranscodeProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed class FfmpegMediaConverter : IMediaConverter
{
    public static IReadOnlyList<ConversionPreset> BuiltInPresets { get; } =
    [
        new("mp4-h264-web", ".mp4", "libx264", "aac", 20, "192k", true),
        new("mkv-hevc-archival", ".mkv", "libx265", "aac", 22, "256k", false),
        new("webm-vp9-compact", ".webm", "libvpx-vp9", "libopus", 30, "128k", false),
        new("audio-flac-lossless", ".flac", null, "flac", null, null, false),
        new("audio-mp3-320", ".mp3", null, "libmp3lame", null, "320k", false),
    ];

    private readonly IFfmpegProcessRunner _runner;
    private readonly string _ffmpegExecutable;

    public FfmpegMediaConverter(IFfmpegProcessRunner runner, string ffmpegExecutable = "ffmpeg")
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrWhiteSpace(ffmpegExecutable);
        _runner = runner;
        _ffmpegExecutable = ffmpegExecutable;
    }

    public async Task<Result<string, MediaError>> ConvertAsync(
        string inputPath,
        string outputPath,
        ConversionPreset preset,
        IProgress<TranscodeProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.NotFound, "Input media file was not found."));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Output file path cannot be empty."));
        }

        ArgumentNullException.ThrowIfNull(preset);
        var fullInput = Path.GetFullPath(inputPath);
        var fullOutput = Path.GetFullPath(outputPath);
        if (string.Equals(fullInput, fullOutput, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Output file path cannot be the same as the input file."));
        }

        var outDir = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        var args = FfmpegCommandBuilder.BuildArguments(inputPath, fullOutput, preset);
        var parser = new FfmpegProgressParser();

        var result = await _runner.RunAsync(
            _ffmpegExecutable,
            args,
            line =>
            {
                var parsed = parser.FeedLine(line);
                if (parsed is not null)
                {
                    progress?.Report(parsed);
                }
            },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return Result.Failure<string, MediaError>(result.Error);
        }

        return result.Value.ExitCode == 0
            ? Result.Success<string, MediaError>(fullOutput)
            : Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"FFmpeg exited with code {result.Value.ExitCode}: {result.Value.StandardError}"));
    }
}

public static class DesktopCaptureCommandBuilder
{
    public static IReadOnlyList<string> BuildDesktopCaptureArguments(
        string outputPartFilePath,
        int frameRate = 30,
        string? audioDeviceName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPartFilePath);
        var clampedFps = Math.Clamp(frameRate, 5, 60);

        var args = new List<string>
        {
            "-y",
            "-hide_banner",
            "-f", "gdigrab",
            "-framerate", clampedFps.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-i", "desktop",
        };

        if (!string.IsNullOrWhiteSpace(audioDeviceName))
        {
            args.Add("-f");
            args.Add("dshow");
            args.Add("-i");
            args.Add($"audio={audioDeviceName}");
            args.Add("-c:a");
            args.Add("aac");
        }

        args.Add("-c:v");
        args.Add("libx264");
        args.Add("-preset");
        args.Add("veryfast");
        args.Add("-pix_fmt");
        args.Add("yuv420p");
        args.Add("-f");
        args.Add("mp4");
        args.Add(Path.GetFullPath(outputPartFilePath));
        return args;
    }

    private static readonly HashSet<string> AllowedRecordSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "rtsp", "rtsps", "rtmp", "rtmps", "mms", "mmsh", "udp", "rtp", "srt"
    };

    public static IReadOnlyList<string> BuildCameraCaptureArguments(
        string outputPartFilePath,
        string videoDeviceName,
        int frameRate = 30,
        string? audioDeviceName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPartFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoDeviceName);
        var clampedFps = Math.Clamp(frameRate, 5, 60);

        var args = new List<string>
        {
            "-y",
            "-hide_banner",
            "-f", "dshow",
            "-framerate", clampedFps.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        var inputSpec = string.IsNullOrWhiteSpace(audioDeviceName)
            ? $"video={videoDeviceName.Trim()}"
            : $"video={videoDeviceName.Trim()}:audio={audioDeviceName.Trim()}";
        args.Add("-i");
        args.Add(inputSpec);

        args.Add("-c:v");
        args.Add("libx264");
        args.Add("-preset");
        args.Add("veryfast");
        args.Add("-pix_fmt");
        args.Add("yuv420p");
        if (!string.IsNullOrWhiteSpace(audioDeviceName))
        {
            args.Add("-c:a");
            args.Add("aac");
        }

        args.Add("-f");
        args.Add("mp4");
        args.Add(Path.GetFullPath(outputPartFilePath));
        return args;
    }

    public static Result<IReadOnlyList<string>, MediaError> BuildStreamRecordArguments(
        string streamUrl,
        string outputPartFilePath)
    {
        if (string.IsNullOrWhiteSpace(streamUrl))
        {
            return Result.Failure<IReadOnlyList<string>, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Stream URL cannot be empty."));
        }

        var trimmed = streamUrl.Trim().Trim('"');
        var parseTarget = trimmed.Replace("://@:", "://0.0.0.0:", StringComparison.Ordinal);
        if (!Uri.TryCreate(parseTarget, UriKind.Absolute, out var uri) ||
            !AllowedRecordSchemes.Contains(uri.Scheme))
        {
            return Result.Failure<IReadOnlyList<string>, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Stream recording supports http, https, rtsp, rtmp, mms, udp, rtp, or srt URLs."));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(outputPartFilePath);
        var inputArg = trimmed.Contains("://@:", StringComparison.Ordinal) ? trimmed : uri.AbsoluteUri;

        IReadOnlyList<string> args =
        [
            "-y",
            "-hide_banner",
            "-v", "warning",
            "-i", inputArg,
            "-c", "copy",
            "-movflags", "+faststart",
            "-f", "mp4",
            Path.GetFullPath(outputPartFilePath),
        ];

        return Result.Success<IReadOnlyList<string>, MediaError>(args);
    }
}

public sealed record CaptureDeviceInventory(IReadOnlyList<string> VideoDevices, IReadOnlyList<string> AudioDevices);

public interface IRecordingService : IAsyncDisposable
{
    bool IsRecording { get; }
    Task<CaptureDeviceInventory> DiscoverCaptureDevicesAsync(CancellationToken cancellationToken = default);
    Task<Result<string, MediaError>> StartDesktopRecordingAsync(string outputPath, int frameRate = 30, string? audioDeviceName = null, CancellationToken cancellationToken = default);
    Task<Result<string, MediaError>> StartCameraRecordingAsync(string outputPath, string videoDeviceName, int frameRate = 30, string? audioDeviceName = null, CancellationToken cancellationToken = default);
    Task<Result<string, MediaError>> StartStreamRecordingAsync(string streamUrl, string outputPath, CancellationToken cancellationToken = default);
    Task<Result<string, MediaError>> StopRecordingAsync(CancellationToken cancellationToken = default);
}

public sealed class FfmpegRecordingService : IRecordingService
{
    private const long MinimumFreeBytes = 100L * 1024 * 1024;
    private readonly IInteractiveFfmpegRunner _runner;
    private readonly string _ffmpegExecutable;

    private IInteractiveFfmpegProcess? _activeProcess;
    private string? _partPath;
    private string? _finalPath;

    public FfmpegRecordingService(IInteractiveFfmpegRunner runner, string ffmpegExecutable = "ffmpeg")
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrWhiteSpace(ffmpegExecutable);
        _runner = runner;
        _ffmpegExecutable = ffmpegExecutable;
    }

    public bool IsRecording => _activeProcess is { HasExited: false };

    public async Task<CaptureDeviceInventory> DiscoverCaptureDevicesAsync(CancellationToken cancellationToken = default)
    {
        if (_runner is not IFfmpegProcessRunner processRunner)
        {
            return new CaptureDeviceInventory(Array.Empty<string>(), Array.Empty<string>());
        }

        var result = await processRunner.RunAsync(
            _ffmpegExecutable,
            ["-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy"],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            return new CaptureDeviceInventory(Array.Empty<string>(), Array.Empty<string>());
        }

        return ParseDShowDeviceOutput(result.Value.StandardError + "\n" + result.Value.StandardOutput);
    }

    public static CaptureDeviceInventory ParseDShowDeviceOutput(string output)
    {
        var video = new List<string>();
        var audio = new List<string>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return new CaptureDeviceInventory(video, audio);
        }

        var quoteRegex = new System.Text.RegularExpressions.Regex("\"([^\"]+)\"\\s*\\(([^)]+)\\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (rawLine.Contains("Alternative name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var match = quoteRegex.Match(rawLine);
            if (!match.Success)
            {
                continue;
            }

            var name = match.Groups[1].Value.Trim();
            var kind = match.Groups[2].Value.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (kind.Contains("video", StringComparison.OrdinalIgnoreCase) && !video.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                video.Add(name);
            }
            else if (kind.Contains("audio", StringComparison.OrdinalIgnoreCase) && !audio.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                audio.Add(name);
            }
            else if (kind.Equals("none", StringComparison.OrdinalIgnoreCase) && !video.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                video.Add(name);
            }
        }

        return new CaptureDeviceInventory(video, audio);
    }

    public Task<Result<string, MediaError>> StartDesktopRecordingAsync(
        string outputPath,
        int frameRate = 30,
        string? audioDeviceName = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Task.FromResult(Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Recording output path cannot be empty.")));
        }

        var partPath = Path.GetFullPath(outputPath) + ".part";
        var args = DesktopCaptureCommandBuilder.BuildDesktopCaptureArguments(partPath, frameRate, audioDeviceName);
        return Task.FromResult(StartProcess(outputPath, partPath, args));
    }

    public Task<Result<string, MediaError>> StartCameraRecordingAsync(
        string outputPath,
        string videoDeviceName,
        int frameRate = 30,
        string? audioDeviceName = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Task.FromResult(Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Recording output path cannot be empty.")));
        }

        if (string.IsNullOrWhiteSpace(videoDeviceName))
        {
            return Task.FromResult(Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Select a DirectShow camera device first.")));
        }

        var partPath = Path.GetFullPath(outputPath) + ".part";
        var args = DesktopCaptureCommandBuilder.BuildCameraCaptureArguments(partPath, videoDeviceName, frameRate, audioDeviceName);
        return Task.FromResult(StartProcess(outputPath, partPath, args));
    }

    public Task<Result<string, MediaError>> StartStreamRecordingAsync(
        string streamUrl,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Task.FromResult(Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Recording output path cannot be empty.")));
        }

        var partPath = Path.GetFullPath(outputPath) + ".part";
        var argsResult = DesktopCaptureCommandBuilder.BuildStreamRecordArguments(streamUrl, partPath);
        return Task.FromResult(argsResult.IsFailure
            ? Result.Failure<string, MediaError>(argsResult.Error)
            : StartProcess(outputPath, partPath, argsResult.Value));
    }

    public async Task<Result<string, MediaError>> StopRecordingAsync(CancellationToken cancellationToken = default)
    {
        var proc = _activeProcess;
        var partPath = _partPath;
        var finalPath = _finalPath;
        _activeProcess = null;
        _partPath = null;
        _finalPath = null;

        if (proc is null || string.IsNullOrWhiteSpace(partPath) || string.IsNullOrWhiteSpace(finalPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "No active recording session."));
        }

        try
        {
            await proc.SendQuitAsync(cancellationToken).ConfigureAwait(false);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Force-disposed below if FFmpeg did not exit cleanly within grace window.
        }
        finally
        {
            await proc.DisposeAsync().ConfigureAwait(false);
        }

        if (!File.Exists(partPath))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"Recording did not produce output file: {proc.StandardError}"));
        }

        File.Move(partPath, finalPath, overwrite: true);
        return Result.Success<string, MediaError>(finalPath);
    }

    private Result<string, MediaError> StartProcess(
        string outputPath,
        string partPath,
        IReadOnlyList<string> args)
    {
        if (IsRecording)
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "A recording is already in progress."));
        }

        var fullFinal = Path.GetFullPath(outputPath);
        var dir = Path.GetDirectoryName(fullFinal);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            var root = Path.GetPathRoot(dir);
            if (!string.IsNullOrEmpty(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady && drive.AvailableFreeSpace < MinimumFreeBytes)
                {
                    return Result.Failure<string, MediaError>(
                        new MediaError(MediaErrorCode.ProcessFailed, "Insufficient free disk space (< 100 MB) to start recording."));
                }
            }
        }

        var startResult = _runner.StartInteractive(_ffmpegExecutable, args);
        if (startResult.IsFailure)
        {
            return Result.Failure<string, MediaError>(startResult.Error);
        }

        _activeProcess = startResult.Value;
        _partPath = partPath;
        _finalPath = fullFinal;
        return Result.Success<string, MediaError>(fullFinal);
    }

    public async ValueTask DisposeAsync()
    {
        if (_activeProcess is not null)
        {
            await _activeProcess.DisposeAsync().ConfigureAwait(false);
            _activeProcess = null;
        }
    }
}
