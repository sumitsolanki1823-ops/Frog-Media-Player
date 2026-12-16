using System.Globalization;
using System.Text.Json;
using FrogPlayer.Core.Results;
using FrogPlayer.Domain.Media;

namespace FrogPlayer.Metadata;

public interface IMetadataExtractor
{
    Task<Result<MediaMetadata, MediaError>> ExtractAsync(string mediaPath, CancellationToken cancellationToken = default);
}

public static class FfprobeMetadataParser
{
    public static Result<MediaMetadata, MediaError> ParseJson(string ffprobeJson)
    {
        if (string.IsNullOrWhiteSpace(ffprobeJson))
        {
            return Result.Failure<MediaMetadata, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "FFprobe JSON output is empty."));
        }

        try
        {
            using var doc = JsonDocument.Parse(ffprobeJson);
            var root = doc.RootElement;

            string? title = null;
            string? artist = null;
            string? album = null;
            string? videoCodec = null;
            string? audioCodec = null;
            int? width = null;
            int? height = null;
            double? frameRate = null;
            bool isHdr = false;

            if (root.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("tags", out var tags))
            {
                title = GetTagIgnoreCase(tags, "title");
                artist = GetTagIgnoreCase(tags, "artist");
                album = GetTagIgnoreCase(tags, "album");
            }

            if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                foreach (var stream in streams.EnumerateArray())
                {
                    var codecType = stream.TryGetProperty("codec_type", out var ct) ? ct.GetString() : null;
                    var codecName = stream.TryGetProperty("codec_name", out var cn) ? cn.GetString() : null;

                    if (string.Equals(codecType, "video", StringComparison.OrdinalIgnoreCase) && videoCodec is null)
                    {
                        videoCodec = codecName;
                        if (stream.TryGetProperty("width", out var w) && w.TryGetInt32(out var wi))
                        {
                            width = wi;
                        }

                        if (stream.TryGetProperty("height", out var h) && h.TryGetInt32(out var hi))
                        {
                            height = hi;
                        }

                        if (stream.TryGetProperty("avg_frame_rate", out var fps))
                        {
                            frameRate = ParseFraction(fps.GetString());
                        }

                        var transfer = stream.TryGetProperty("color_transfer", out var ctr) ? ctr.GetString() : null;
                        isHdr = string.Equals(transfer, "smpte2084", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(transfer, "arib-std-b67", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (string.Equals(codecType, "audio", StringComparison.OrdinalIgnoreCase) && audioCodec is null)
                    {
                        audioCodec = codecName;
                    }
                }
            }

            return Result.Success<MediaMetadata, MediaError>(
                new MediaMetadata(title, artist, album, null, null, videoCodec, audioCodec, width, height, frameRate, null, null, isHdr));
        }
        catch (JsonException ex)
        {
            return Result.Failure<MediaMetadata, MediaError>(
                new MediaError(MediaErrorCode.InvalidInput, "Failed to parse FFprobe JSON.", ex));
        }
    }

    private static string? GetTagIgnoreCase(JsonElement tags, string key)
    {
        foreach (var prop in tags.EnumerateObject())
        {
            if (string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                return prop.Value.GetString();
            }
        }

        return null;
    }

    private static double? ParseFraction(string? fraction)
    {
        if (string.IsNullOrWhiteSpace(fraction))
        {
            return null;
        }

        var parts = fraction.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], CultureInfo.InvariantCulture, out var num) &&
            double.TryParse(parts[1], CultureInfo.InvariantCulture, out var den) &&
            den > 0)
        {
            return Math.Round(num / den, 3);
        }

        return double.TryParse(fraction, CultureInfo.InvariantCulture, out var val) ? val : null;
    }
}
