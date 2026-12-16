using System.Globalization;

namespace FrogPlayer.Conversion;

public sealed record ConversionPreset(
    string Id,
    string ContainerExtension,
    string? VideoCodec,
    string AudioCodec,
    int? Crf = 20,
    string? AudioBitrate = "192k",
    bool FastStart = true);

public sealed record TranscodeProgress(TimeSpan ProcessedDuration, double SpeedMultiplier, bool IsFinished);

public static class FfmpegCommandBuilder
{
    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputPath, ConversionPreset preset)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(preset);

        var args = new List<string>
        {
            "-y",
            "-hide_banner",
            "-v", "warning",
            "-progress", "pipe:1",
            "-nostats",
            "-i", Path.GetFullPath(inputPath),
        };

        if (string.IsNullOrWhiteSpace(preset.VideoCodec))
        {
            args.Add("-vn");
        }
        else
        {
            args.Add("-c:v");
            args.Add(preset.VideoCodec);
            if (preset.Crf.HasValue)
            {
                args.Add("-crf");
                args.Add(preset.Crf.Value.ToString(CultureInfo.InvariantCulture));
            }
        }

        args.Add("-c:a");
        args.Add(preset.AudioCodec);
        if (!string.IsNullOrWhiteSpace(preset.AudioBitrate))
        {
            args.Add("-b:a");
            args.Add(preset.AudioBitrate);
        }

        if (preset.FastStart && preset.ContainerExtension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("-movflags");
            args.Add("+faststart");
        }

        args.Add(Path.GetFullPath(outputPath));
        return args;
    }
}

public sealed class FfmpegProgressParser
{
    private long _outTimeMicroseconds;
    private double _speed = 1.0;

    public TranscodeProgress? FeedLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var idx = line.IndexOf('=', StringComparison.Ordinal);
        if (idx <= 0)
        {
            return null;
        }

        var key = line[..idx].Trim();
        var value = line[(idx + 1)..].Trim();

        switch (key)
        {
            case "out_time_us":
            case "out_time_ms" when key == "out_time_us":
                if (long.TryParse(value, CultureInfo.InvariantCulture, out var us) && us >= 0)
                {
                    _outTimeMicroseconds = us;
                }

                break;

            case "speed":
                var cleaned = value.TrimEnd('x', 'X', ' ');
                if (double.TryParse(cleaned, CultureInfo.InvariantCulture, out var spd) && spd >= 0)
                {
                    _speed = spd;
                }

                break;

            case "progress":
                var finished = string.Equals(value, "end", StringComparison.OrdinalIgnoreCase);
                return new TranscodeProgress(TimeSpan.FromTicks(_outTimeMicroseconds * 10), _speed, finished);
        }

        return null;
    }
}
