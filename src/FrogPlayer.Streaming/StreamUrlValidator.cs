using FrogPlayer.Core.Results;

namespace FrogPlayer.Streaming;

public enum StreamBufferProfile
{
    LowLatency = 300,
    Balanced = 1000,
    UnstableNetwork = 3000,
}

public sealed record CastTarget(string Id, string FriendlyName, string Protocol, Uri Endpoint);

public interface ICastDeviceDiscovery
{
    Task<IReadOnlyList<CastTarget>> DiscoverAsync(CancellationToken cancellationToken = default);
}

public static class StreamUrlValidator
{
    private static readonly HashSet<string> AllowedSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "rtsp", "rtsps", "rtp", "udp", "mms", "mmsh", "mmst", "rtmp", "rtmps", "srt", "ftp", "ftps", "smb", "tcp", "icyx"
    };

    public static Result<Uri, MediaError> ValidateRemoteStreamUri(string rawUri)
    {
        var res = ValidateRemoteStreamMrl(rawUri);
        return res.IsSuccess
            ? Result.Success<Uri, MediaError>(res.Value.ParsedUri)
            : Result.Failure<Uri, MediaError>(res.Error);
    }

    public static Result<(Uri ParsedUri, string LibVlcMrl), MediaError> ValidateRemoteStreamMrl(string rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri))
        {
            return Result.Failure<(Uri, string), MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Stream URI cannot be empty."));
        }

        var trimmed = rawUri.Trim().Trim('"', '\'');
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            if (trimmed.Contains(':', StringComparison.Ordinal))
            {
                if (Uri.TryCreate(trimmed, UriKind.Absolute, out var explicitUri))
                {
                    if (!AllowedSchemes.Contains(explicitUri.Scheme))
                    {
                        return Result.Failure<(Uri, string), MediaError>(
                            new MediaError(MediaErrorCode.SecurityViolation, $"Disallowed URI scheme '{explicitUri.Scheme}'."));
                    }

                    return Result.Success<(Uri, string), MediaError>((explicitUri, explicitUri.AbsoluteUri));
                }

                return Result.Failure<(Uri, string), MediaError>(
                    new MediaError(MediaErrorCode.InvalidInput, "Malformed stream URI."));
            }

            if (trimmed.Contains('.', StringComparison.Ordinal) && !trimmed.Any(char.IsWhiteSpace))
            {
                trimmed = "https://" + trimmed;
            }
            else
            {
                return Result.Failure<(Uri, string), MediaError>(
                    new MediaError(MediaErrorCode.InvalidInput, "Malformed stream URI."));
            }
        }

        // VLC bind syntax like udp://@:1234 or rtp://@:5004 omits host after '@', which fails Uri.TryCreate unless a placeholder host is supplied.
        var normalizedForUri = trimmed.Replace("://@:", "://0.0.0.0:", StringComparison.Ordinal);
        if (!Uri.TryCreate(normalizedForUri, UriKind.Absolute, out var uri))
        {
            return Result.Failure<(Uri, string), MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Malformed stream URI."));
        }

        if (!AllowedSchemes.Contains(uri.Scheme))
        {
            return Result.Failure<(Uri, string), MediaError>(
                new MediaError(MediaErrorCode.SecurityViolation, $"Disallowed URI scheme '{uri.Scheme}'."));
        }

        var mrl = trimmed.Contains("://@:", StringComparison.Ordinal) ? trimmed : uri.AbsoluteUri;
        return Result.Success<(Uri, string), MediaError>((uri, mrl));
    }
}
