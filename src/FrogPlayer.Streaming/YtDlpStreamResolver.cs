using System.Diagnostics;
using System.Text.Json;
using FrogPlayer.Core.Results;
using FrogPlayer.Domain.Playback;

namespace FrogPlayer.Streaming;

public sealed record ResolvedStreamResult(
    string StreamMrl,
    string DisplayTitle,
    bool ResolvedByExternalTool,
    string? AudioSlaveMrl = null,
    TimeSpan Duration = default,
    string SelectedQualityLabel = "Auto",
    IReadOnlyList<StreamQualityOption>? QualityOptions = null,
    IReadOnlyList<StreamQualityOption>? AudioOnlyOptions = null);

public interface IStreamUrlResolver
{
    bool IsExtractorCandidate(Uri uri);

    Task<Result<ResolvedStreamResult, MediaError>> ResolvePlayableStreamAsync(
        Uri uri,
        string originalMrl,
        CancellationToken cancellationToken = default);

    Task<Result<ResolvedStreamResult, MediaError>> AnalyzeStreamAsync(
        Uri uri,
        string originalMrl,
        string preferredQualityKey = "Auto",
        double measuredSpeedMbps = 12.0,
        CancellationToken cancellationToken = default) =>
        ResolvePlayableStreamAsync(uri, originalMrl, cancellationToken);
}

public static class NetworkSpeedTracker
{
    private static double _lastMeasuredMbps = 12.0;

    public static double CurrentMbps => Volatile.Read(ref _lastMeasuredMbps);

    public static void RecordThroughputBytes(long bytes, TimeSpan elapsed)
    {
        if (bytes <= 0 || elapsed.TotalSeconds <= 0.01)
        {
            return;
        }

        var instantMbps = (bytes * 8.0) / (elapsed.TotalSeconds * 1_000_000.0);
        if (double.IsFinite(instantMbps) && instantMbps > 0.05)
        {
            var prev = Volatile.Read(ref _lastMeasuredMbps);
            var smoothed = (prev * 0.65) + (instantMbps * 0.35);
            Volatile.Write(ref _lastMeasuredMbps, Math.Clamp(smoothed, 0.2, 2000.0));
        }
    }

    public static int RecommendMaxHeight(double mbps) => mbps switch
    {
        < 1.2 => 240,
        < 2.5 => 360,
        < 5.0 => 480,
        < 10.0 => 720,
        < 22.0 => 1080,
        < 45.0 => 1440,
        _ => 2160,
    };
}

public static class YtDlpExecutableLocator
{
    public static string Locate()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "yt-dlp.exe"),
            Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var probeExe = Path.Combine(dir, "yt-dlp.exe");
                    if (File.Exists(probeExe))
                    {
                        return probeExe;
                    }

                    var probeRaw = Path.Combine(dir, "yt-dlp");
                    if (File.Exists(probeRaw))
                    {
                        return probeRaw;
                    }
                }
                catch
                {
                    // Skip malformed PATH entries.
                }
            }
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            var winGetPackages = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(winGetPackages))
            {
                try
                {
                    var match = Directory.EnumerateFiles(winGetPackages, "yt-dlp.exe", SearchOption.AllDirectories)
                        .FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(match))
                    {
                        return match;
                    }
                }
                catch
                {
                    // Ignore restricted package subdirectories.
                }
            }
        }

        return string.Empty;
    }
}

public sealed class YtDlpStreamResolver : IStreamUrlResolver
{
    private static readonly HashSet<string> ExtractorHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com",
        "www.youtube.com",
        "m.youtube.com",
        "music.youtube.com",
        "youtu.be",
        "youtube-nocookie.com",
        "vimeo.com",
        "www.vimeo.com",
        "player.vimeo.com",
        "twitch.tv",
        "www.twitch.tv",
        "clips.twitch.tv",
        "dailymotion.com",
        "www.dailymotion.com",
        "dai.ly",
        "soundcloud.com",
        "www.soundcloud.com",
        "x.com",
        "twitter.com",
        "www.twitter.com",
        "reddit.com",
        "www.reddit.com",
        "tiktok.com",
        "www.tiktok.com",
        "instagram.com",
        "www.instagram.com",
        "facebook.com",
        "www.facebook.com",
        "fb.watch",
        "bilibili.com",
        "www.bilibili.com",
    };

    private static readonly HashSet<string> DirectMediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".avi", ".mov", ".m4v", ".ts", ".m2ts",
        ".mp3", ".aac", ".flac", ".wav", ".ogg", ".opus", ".m4a",
        ".m3u", ".m3u8", ".mpd", ".pls", ".xspf", ".sdp"
    };

    private readonly Func<string> _locateExecutable;
    private readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<(int ExitCode, string StdOut, string StdErr)>> _runProcess;

    public YtDlpStreamResolver(
        Func<string>? locateExecutable = null,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<(int ExitCode, string StdOut, string StdErr)>>? runProcess = null)
    {
        _locateExecutable = locateExecutable ?? YtDlpExecutableLocator.Locate;
        _runProcess = runProcess ?? RunYtDlpProcessAsync;
    }

    public bool IsExtractorCandidate(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var ext = Path.GetExtension(uri.AbsolutePath);
        if (!string.IsNullOrWhiteSpace(ext) && DirectMediaExtensions.Contains(ext))
        {
            return false;
        }

        return ExtractorHosts.Contains(uri.Host);
    }

    public Task<Result<ResolvedStreamResult, MediaError>> ResolvePlayableStreamAsync(
        Uri uri,
        string originalMrl,
        CancellationToken cancellationToken = default) =>
        AnalyzeStreamAsync(uri, originalMrl, "Auto", NetworkSpeedTracker.CurrentMbps, cancellationToken);

    public async Task<Result<ResolvedStreamResult, MediaError>> AnalyzeStreamAsync(
        Uri uri,
        string originalMrl,
        string preferredQualityKey = "Auto",
        double measuredSpeedMbps = 12.0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);

        var defaultLabel = BuildDefaultLabel(uri, originalMrl);
        if (!IsExtractorCandidate(uri))
        {
            var directOpt = new StreamQualityOption(
                "Original",
                "Original Stream",
                0,
                0,
                "Direct",
                Path.GetExtension(uri.AbsolutePath).TrimStart('.'),
                0,
                originalMrl,
                IsOriginal: true);
            return Result.Success<ResolvedStreamResult, MediaError>(
                new ResolvedStreamResult(
                    originalMrl,
                    defaultLabel,
                    ResolvedByExternalTool: false,
                    QualityOptions: [directOpt]));
        }

        var exePath = _locateExecutable();
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return Result.Failure<ResolvedStreamResult, MediaError>(
                new MediaError(
                    MediaErrorCode.NotFound,
                    "This site requires yt-dlp to extract playable streams. Install yt-dlp or place yt-dlp.exe in Frog Player's tools folder."));
        }

        var jsonAttempts = BuildJsonAttemptArgumentSets(uri);
        string? lastError = null;

        foreach (var args in jsonAttempts)
        {
            var (exitCode, stdout, stderr) = await _runProcess(exePath, args, cancellationToken).ConfigureAwait(false);
            if (exitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
            {
                if (TryParseJsonInfo(stdout, defaultLabel, preferredQualityKey, measuredSpeedMbps, out var parsedJsonResult))
                {
                    return Result.Success<ResolvedStreamResult, MediaError>(parsedJsonResult);
                }

                // Support lightweight custom mock outputs or fallback print outputs seamlessly.
                if (TryExtractStreamFromOutput(stdout, defaultLabel, out var textTitle, out var textMrl))
                {
                    var opt = new StreamQualityOption("Original", "Original", 0, 0, "auto", "mp4", 0, textMrl, IsOriginal: true);
                    return Result.Success<ResolvedStreamResult, MediaError>(
                        new ResolvedStreamResult(textMrl, textTitle, ResolvedByExternalTool: true, SelectedQualityLabel: "Original", QualityOptions: [opt]));
                }
            }

            lastError = ExtractYtDlpErrorLine(stderr) ?? lastError;
        }

        // Legacy fallback using lightweight --print extraction when full -J fails.
        foreach (var args in BuildAttemptArgumentSets(uri))
        {
            var (exitCode, stdout, stderr) = await _runProcess(exePath, args, cancellationToken).ConfigureAwait(false);
            if (exitCode == 0 && TryExtractStreamFromOutput(stdout, defaultLabel, out var title, out var streamMrl))
            {
                var opt = new StreamQualityOption("360p", "360p", 360, 30, "h264", "mp4", 0, streamMrl);
                return Result.Success<ResolvedStreamResult, MediaError>(
                    new ResolvedStreamResult(streamMrl, title, ResolvedByExternalTool: true, SelectedQualityLabel: "360p", QualityOptions: [opt]));
            }

            lastError = ExtractYtDlpErrorLine(stderr) ?? lastError;
        }

        return Result.Failure<ResolvedStreamResult, MediaError>(
            new MediaError(
                MediaErrorCode.ProcessFailed,
                string.IsNullOrWhiteSpace(lastError)
                    ? $"yt-dlp could not extract a playable stream from '{uri.Host}'."
                    : $"yt-dlp error: {lastError}"));
    }

    public static StreamQualityOption SelectQualityOption(
        IReadOnlyList<StreamQualityOption> availableOptions,
        string preferredQualityKey,
        double measuredSpeedMbps)
    {
        ArgumentNullException.ThrowIfNull(availableOptions);
        var concrete = availableOptions.Where(static o => !o.IsAutoOption && !o.IsAudioOnly).ToList();
        if (concrete.Count == 0)
        {
            return availableOptions[0];
        }

        if (!string.Equals(preferredQualityKey, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            var exact = concrete.FirstOrDefault(o => string.Equals(o.Key, preferredQualityKey, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            if (TryParseHeightKey(preferredQualityKey, out var targetHeight))
            {
                var nearest = concrete
                    .OrderBy(o => Math.Abs(o.Height - targetHeight))
                    .ThenByDescending(o => o.Height)
                    .First();
                return nearest;
            }
        }

        var maxHeight = NetworkSpeedTracker.RecommendMaxHeight(measuredSpeedMbps);
        var autoMatch = concrete
            .Where(o => o.Height > 0 && o.Height <= maxHeight)
            .OrderByDescending(o => o.Height)
            .ThenByDescending(o => o.Fps)
            .FirstOrDefault();

        return autoMatch ?? concrete.OrderBy(o => o.Height).First();
    }

    internal static bool TryParseJsonInfo(
        string jsonText,
        string fallbackTitle,
        string preferredQualityKey,
        double measuredSpeedMbps,
        out ResolvedStreamResult resolved)
    {
        resolved = null!;
        var trimmed = jsonText.TrimStart();
        if (!trimmed.StartsWith('{'))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;
            var title = root.TryGetProperty("title", out var tProp) && tProp.ValueKind == JsonValueKind.String
                ? tProp.GetString() ?? fallbackTitle
                : fallbackTitle;
            if (title.Length > 100)
            {
                title = title[..100];
            }

            var duration = root.TryGetProperty("duration", out var durProp) && durProp.ValueKind == JsonValueKind.Number
                ? TimeSpan.FromSeconds(Math.Max(0, durProp.GetDouble()))
                : TimeSpan.Zero;

            if (!root.TryGetProperty("formats", out var formatsEl) || formatsEl.ValueKind != JsonValueKind.Array)
            {
                var direct = root.TryGetProperty("url", out var urlProp) ? urlProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(direct) || StreamUrlValidator.ValidateRemoteStreamMrl(direct).IsFailure)
                {
                    return false;
                }

                var directOpt = new StreamQualityOption("Original", "Original", 0, 0, "auto", "mp4", 0, direct, IsOriginal: true);
                resolved = new ResolvedStreamResult(direct, title, true, null, duration, "Original", [directOpt]);
                return true;
            }

            var parsedFormats = new List<RawFormatEntry>();
            foreach (var f in formatsEl.EnumerateArray())
            {
                var url = f.TryGetProperty("url", out var u) ? u.GetString() : null;
                if (string.IsNullOrWhiteSpace(url) || StreamUrlValidator.ValidateRemoteStreamMrl(url).IsFailure)
                {
                    continue;
                }

                var proto = f.TryGetProperty("protocol", out var p) ? p.GetString() ?? string.Empty : string.Empty;
                if (!proto.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                    !proto.StartsWith("m3u8", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var ext = f.TryGetProperty("ext", out var e) ? e.GetString() ?? string.Empty : string.Empty;
                var vcodec = f.TryGetProperty("vcodec", out var vc) ? vc.GetString() ?? "none" : "none";
                var acodec = f.TryGetProperty("acodec", out var ac) ? ac.GetString() ?? "none" : "none";
                var height = f.TryGetProperty("height", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetInt32() : 0;
                var fps = f.TryGetProperty("fps", out var fp) && fp.ValueKind == JsonValueKind.Number ? (int)Math.Round(fp.GetDouble()) : 0;
                var abr = f.TryGetProperty("abr", out var ab) && ab.ValueKind == JsonValueKind.Number ? ab.GetDouble() : 0;
                var tbr = f.TryGetProperty("tbr", out var tb) && tb.ValueKind == JsonValueKind.Number ? tb.GetDouble() : 0;
                long bytes = 0;
                if (f.TryGetProperty("filesize", out var fs) && fs.ValueKind == JsonValueKind.Number)
                {
                    bytes = fs.GetInt64();
                }
                else if (f.TryGetProperty("filesize_approx", out var fsa) && fsa.ValueKind == JsonValueKind.Number)
                {
                    bytes = fsa.GetInt64();
                }

                parsedFormats.Add(new RawFormatEntry(url, ext, vcodec, acodec, height, fps, abr, tbr, bytes));
            }

            // Pick best AAC/M4A audio first (widest compatibility with MP4/LibVLC :input-slave & lossless FFmpeg muxing)
            var audioCandidates = parsedFormats
                .Where(static x => x.VCodec == "none" && x.ACodec != "none")
                .OrderByDescending(static x => x.Ext.Equals("m4a", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenByDescending(static x => x.Abr)
                .ToList();
            var bestM4aAudio = audioCandidates.FirstOrDefault(static x => x.Ext.Equals("m4a", StringComparison.OrdinalIgnoreCase))
                ?? audioCandidates.FirstOrDefault();

            var videoByHeight = new Dictionary<int, StreamQualityOption>();
            foreach (var group in parsedFormats
                .Where(static x => x.VCodec != "none" && x.Height > 0)
                .GroupBy(static x => NormalizeBucketHeight(x.Height)))
            {
                var bucketHeight = group.Key;
                // Prefer muxed MP4 H.264 if available; otherwise adaptive H.264 MP4 > VP9 WebM + best M4A/Audio.
                var bestFormat = group
                    .OrderByDescending(static x => x.ACodec != "none" && x.Ext.Equals("mp4", StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                    .ThenByDescending(static x => x.Ext.Equals("mp4", StringComparison.OrdinalIgnoreCase) && x.VCodec.StartsWith("avc1", StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                    .ThenByDescending(static x => x.Ext.Equals("mp4", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenByDescending(static x => x.Fps)
                    .ThenByDescending(static x => x.Tbr)
                    .First();

                var needsAudioSlave = bestFormat.ACodec == "none" && bestM4aAudio is not null;
                var totalBytes = bestFormat.Bytes + (needsAudioSlave ? bestM4aAudio!.Bytes : 0);
                var label = FormatQualityLabel(bucketHeight);
                var key = $"{bucketHeight}p";

                videoByHeight[bucketHeight] = new StreamQualityOption(
                    key,
                    label,
                    bucketHeight,
                    bestFormat.Fps,
                    ShortCodecName(bestFormat.VCodec),
                    bestFormat.Ext,
                    totalBytes,
                    bestFormat.Url,
                    needsAudioSlave ? bestM4aAudio!.Url : null);
            }

            if (videoByHeight.Count == 0)
            {
                return false;
            }

            var concreteQualities = videoByHeight.Values.OrderByDescending(static q => q.Height).ToList();
            var highest = concreteQualities[0];
            if (highest.Height > 2160)
            {
                concreteQualities.Insert(0, highest with { Key = "Original", Label = "Original", IsOriginal = true });
            }

            var selected = SelectQualityOption(concreteQualities, preferredQualityKey, measuredSpeedMbps);
            var isAutoSelected = string.Equals(preferredQualityKey, "Auto", StringComparison.OrdinalIgnoreCase);

            var uiQualityList = new List<StreamQualityOption>(concreteQualities.Count + 1)
            {
                new(
                    "Auto",
                    $"Auto ({selected.Label})",
                    selected.Height,
                    selected.Fps,
                    selected.Codec,
                    selected.Container,
                    selected.EstimatedBytes,
                    selected.VideoUrl,
                    selected.AudioUrl,
                    IsAutoOption: true),
            };
            uiQualityList.AddRange(concreteQualities);

            var audioOnlyList = new List<StreamQualityOption>();
            foreach (var aud in audioCandidates.GroupBy(static a => a.Ext.ToLowerInvariant()).Select(static g => g.First()))
            {
                audioOnlyList.Add(new StreamQualityOption(
                    $"audio-{aud.Ext}",
                    $"Audio Only ({aud.Ext.ToUpperInvariant()} {(int)Math.Round(aud.Abr)} kbps)",
                    0,
                    0,
                    ShortCodecName(aud.ACodec),
                    aud.Ext,
                    aud.Bytes,
                    aud.Url,
                    IsAudioOnly: true));
            }

            if (bestM4aAudio is not null)
            {
                audioOnlyList.Add(new StreamQualityOption(
                    "audio-mp3",
                    "Audio Only (Convert to MP3)",
                    0,
                    0,
                    "mp3",
                    "mp3",
                    bestM4aAudio.Bytes,
                    bestM4aAudio.Url,
                    IsAudioOnly: true));
            }

            var displayQualityLabel = isAutoSelected ? $"Auto ({selected.Label})" : selected.Label;
            resolved = new ResolvedStreamResult(
                selected.VideoUrl,
                title,
                ResolvedByExternalTool: true,
                selected.AudioUrl,
                duration,
                displayQualityLabel,
                uiQualityList,
                audioOnlyList);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static IReadOnlyList<IReadOnlyList<string>> BuildJsonAttemptArgumentSets(Uri uri)
    {
        var url = uri.AbsoluteUri;
        var list = new List<IReadOnlyList<string>>(2)
        {
            new[] { "--no-playlist", "--no-warnings", "-J", url },
        };

        if (IsYouTubeHost(uri.Host))
        {
            list.Add(["--no-playlist", "--no-warnings", "--extractor-args", "youtube:player_client=android_vr", "-J", url]);
        }

        return list;
    }

    internal static IReadOnlyList<IReadOnlyList<string>> BuildAttemptArgumentSets(Uri uri)
    {
        var url = uri.AbsoluteUri;
        var baseArgs = new[]
        {
            "--no-playlist",
            "--no-warnings",
            "-f",
            "b[ext=mp4][protocol^=http]/b[protocol^=http]/b",
            "--print",
            "%(title)s\n%(url)s",
        };

        var list = new List<IReadOnlyList<string>>(2) { new List<string>(baseArgs) { url } };

        if (IsYouTubeHost(uri.Host))
        {
            var androidVr = new List<string>(baseArgs)
            {
                "--extractor-args",
                "youtube:player_client=android_vr",
                url,
            };
            list.Add(androidVr);
        }

        return list;
    }

    internal static bool TryExtractStreamFromOutput(
        string stdout,
        string fallbackTitle,
        out string title,
        out string validatedStreamMrl)
    {
        title = fallbackTitle;
        validatedStreamMrl = string.Empty;

        if (string.IsNullOrWhiteSpace(stdout))
        {
            return false;
        }

        var lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? rawUrl = null;
        string? extractedTitle = null;

        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i];
            if (rawUrl is null &&
                (line.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                 line.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            {
                rawUrl = line;
            }
            else if (rawUrl is not null && extractedTitle is null)
            {
                extractedTitle = line;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return false;
        }

        var validated = StreamUrlValidator.ValidateRemoteStreamMrl(rawUrl);
        if (validated.IsFailure)
        {
            return false;
        }

        validatedStreamMrl = validated.Value.LibVlcMrl;
        if (!string.IsNullOrWhiteSpace(extractedTitle) && !string.Equals(extractedTitle, "NA", StringComparison.OrdinalIgnoreCase))
        {
            title = extractedTitle.Length > 100 ? extractedTitle[..100] : extractedTitle;
        }

        return true;
    }

    private static int NormalizeBucketHeight(int height) => height switch
    {
        >= 2000 => 2160,
        >= 1300 => 1440,
        >= 950 => 1080,
        >= 650 => 720,
        >= 420 => 480,
        >= 300 => 360,
        >= 200 => 240,
        _ => 144,
    };

    private static string FormatQualityLabel(int height) => height switch
    {
        >= 2160 => "2160p 4K",
        >= 1440 => "1440p 2K",
        >= 1080 => "1080p Full HD",
        >= 720 => "720p HD",
        >= 480 => "480p",
        >= 360 => "360p",
        >= 240 => "240p",
        _ => "144p",
    };

    private static bool TryParseHeightKey(string key, out int height)
    {
        height = 0;
        var digits = new string(key.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out height) && height > 0;
    }

    private static string ShortCodecName(string codec)
    {
        if (string.IsNullOrWhiteSpace(codec) || codec == "none") return string.Empty;
        var dot = codec.IndexOf('.');
        return dot > 0 ? codec[..dot] : codec;
    }

    private static string? ExtractYtDlpErrorLine(string? stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
        {
            return null;
        }

        var lines = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.LastOrDefault(static l => l.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            ?? lines.LastOrDefault();
    }

    private static bool IsYouTubeHost(string host) =>
        host.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) ||
        host.Contains("youtube-nocookie.com", StringComparison.OrdinalIgnoreCase);

    private static string BuildDefaultLabel(Uri uri, string originalMrl)
    {
        var host = string.IsNullOrWhiteSpace(uri.Host) ? originalMrl : uri.Host;
        var label = $"{host}{uri.AbsolutePath.TrimEnd('/')}";
        return string.IsNullOrWhiteSpace(label) || label.Length > 72 ? host : label;
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunYtDlpProcessAsync(
        string exePath,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            },
        };

        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        if (!process.Start())
        {
            return (-1, string.Empty, "Failed to start yt-dlp.");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            return (process.ExitCode, stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Best-effort cleanup on timeout/cancel.
            }

            return (-1, string.Empty, cancellationToken.IsCancellationRequested
                ? "Cancelled."
                : "yt-dlp timed out while resolving stream URL.");
        }
    }

    private sealed record RawFormatEntry(
        string Url,
        string Ext,
        string VCodec,
        string ACodec,
        int Height,
        int Fps,
        double Abr,
        double Tbr,
        long Bytes);
}
