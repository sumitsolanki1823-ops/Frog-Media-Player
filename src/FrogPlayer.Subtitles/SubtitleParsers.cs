using System.Globalization;
using System.Text.RegularExpressions;
using FrogPlayer.Domain.Playback;

namespace FrogPlayer.Subtitles;

public interface ISubtitleParser
{
    IReadOnlyList<SubtitleCue> Parse(string content);
}

public sealed partial class SrtSubtitleParser : ISubtitleParser
{
    [GeneratedRegex(@"^\s*(?<start>\d{1,2}:\d{2}:\d{2}[,\.]\d{1,3})\s*-->\s*(?<end>\d{1,2}:\d{2}:\d{2}[,\.]\d{1,3})", RegexOptions.Compiled)]
    private static partial Regex TimeRangeRegex();

    [GeneratedRegex(@"<script\b[^>]*>[\s\S]*?</script>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ScriptTagRegex();

    public IReadOnlyList<SubtitleCue> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<SubtitleCue>();
        }

        var normalized = content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        var blocks = normalized.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var cues = new List<SubtitleCue>(blocks.Length);
        var autoIndex = 1;

        foreach (var block in blocks)
        {
            var lines = block.Split('\n');
            if (lines.Length < 2)
            {
                continue;
            }

            var timeLineIndex = TimeRangeRegex().IsMatch(lines[0]) ? 0 : 1;
            if (timeLineIndex >= lines.Length)
            {
                continue;
            }

            var match = TimeRangeRegex().Match(lines[timeLineIndex]);
            if (!match.Success)
            {
                continue;
            }

            if (!TryParseTimestamp(match.Groups["start"].Value, out var start) ||
                !TryParseTimestamp(match.Groups["end"].Value, out var end) ||
                end < start)
            {
                continue;
            }

            var text = string.Join('\n', lines.Skip(timeLineIndex + 1)).Trim();
            text = ScriptTagRegex().Replace(text, string.Empty);
            if (!string.IsNullOrEmpty(text))
            {
                cues.Add(new SubtitleCue(autoIndex++, start, end, text));
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }

    internal static bool TryParseTimestamp(string raw, out TimeSpan result)
    {
        var normalized = raw.Trim().Replace(',', '.');
        return TimeSpan.TryParseExact(
            normalized,
            [@"hh\:mm\:ss\.fff", @"h\:mm\:ss\.fff", @"hh\:mm\:ss\.ff", @"hh\:mm\:ss\.f", @"mm\:ss\.fff"],
            CultureInfo.InvariantCulture,
            out result);
    }
}

public sealed partial class WebVttSubtitleParser : ISubtitleParser
{
    [GeneratedRegex(@"^\s*(?<start>(?:\d{1,2}:)?\d{2}:\d{2}\.\d{3})\s*-->\s*(?<end>(?:\d{1,2}:)?\d{2}:\d{2}\.\d{3})", RegexOptions.Compiled)]
    private static partial Regex VttTimeRegex();

    public IReadOnlyList<SubtitleCue> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<SubtitleCue>();
        }

        var normalized = content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        var blocks = normalized.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var cues = new List<SubtitleCue>();
        var index = 1;

        foreach (var block in blocks)
        {
            if (block.StartsWith("WEBVTT", StringComparison.OrdinalIgnoreCase) ||
                block.StartsWith("NOTE", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var lines = block.Split('\n');
            var timeLineIndex = Array.FindIndex(lines, static l => VttTimeRegex().IsMatch(l));
            if (timeLineIndex < 0)
            {
                continue;
            }

            var match = VttTimeRegex().Match(lines[timeLineIndex]);
            if (!SrtSubtitleParser.TryParseTimestamp(match.Groups["start"].Value, out var start) ||
                !SrtSubtitleParser.TryParseTimestamp(match.Groups["end"].Value, out var end) ||
                end < start)
            {
                continue;
            }

            var text = string.Join('\n', lines.Skip(timeLineIndex + 1)).Trim();
            if (!string.IsNullOrEmpty(text))
            {
                cues.Add(new SubtitleCue(index++, start, end, text));
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }
}

public sealed partial class AssSubtitleParser : ISubtitleParser
{
    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.Compiled)]
    private static partial Regex OverrideTagRegex();

    public IReadOnlyList<SubtitleCue> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<SubtitleCue>();
        }

        var cues = new List<SubtitleCue>();
        var index = 1;
        foreach (var rawLine in content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (!rawLine.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var payload = rawLine["Dialogue:".Length..].TrimStart();
            var fields = payload.Split(',', 10);
            if (fields.Length < 10)
            {
                continue;
            }

            if (!TryParseAssTime(fields[1], out var start) ||
                !TryParseAssTime(fields[2], out var end) ||
                end < start)
            {
                continue;
            }

            var rawText = fields[9].Replace(@"\N", "\n", StringComparison.Ordinal).Replace(@"\n", "\n", StringComparison.Ordinal);
            var cleanText = OverrideTagRegex().Replace(rawText, string.Empty).Trim();
            if (!string.IsNullOrEmpty(cleanText))
            {
                cues.Add(new SubtitleCue(index++, start, end, cleanText, fields[9]));
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }

    private static bool TryParseAssTime(string raw, out TimeSpan result) =>
        TimeSpan.TryParseExact(raw.Trim(), [@"h\:mm\:ss\.ff", @"hh\:mm\:ss\.ff"], CultureInfo.InvariantCulture, out result);
}

/// <summary>
/// MicroDVD (<c>.sub</c>) parser. Frame-based timings default to 25 fps and honor the
/// optional <c>{1}{1}23.976</c> header emitted by authoring tools.
/// </summary>
public sealed partial class MicroDvdSubtitleParser : ISubtitleParser
{
    public const double DefaultFramesPerSecond = 25.0;

    [GeneratedRegex(@"^\{(?<start>\d+)\}\{(?<end>\d+)\}(?<text>.*)$", RegexOptions.Compiled)]
    private static partial Regex FrameLineRegex();

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.Compiled)]
    private static partial Regex InlineStyleRegex();

    public IReadOnlyList<SubtitleCue> Parse(string content) => Parse(content, FramesPerSecond);

    /// <summary>Frames per second used when a file carries no <c>{1}{1}fps</c> header.</summary>
    public double FramesPerSecond { get; init; } = DefaultFramesPerSecond;

    public static IReadOnlyList<SubtitleCue> Parse(string content, double framesPerSecond)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<SubtitleCue>();
        }

        var fps = IsUsableFps(framesPerSecond) ? framesPerSecond : DefaultFramesPerSecond;
        var normalized = content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        var cues = new List<SubtitleCue>();
        var index = 1;

        foreach (var rawLine in normalized.Split('\n'))
        {
            var match = FrameLineRegex().Match(rawLine.Trim());
            if (!match.Success ||
                !long.TryParse(match.Groups["start"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var startFrame) ||
                !long.TryParse(match.Groups["end"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var endFrame))
            {
                continue;
            }

            var rawText = match.Groups["text"].Value.Trim();
            if (startFrame == endFrame &&
                cues.Count == 0 &&
                double.TryParse(rawText, NumberStyles.Float, CultureInfo.InvariantCulture, out var headerFps) &&
                IsUsableFps(headerFps))
            {
                fps = headerFps;
                continue;
            }

            if (endFrame < startFrame ||
                !TryFramesToTimeSpan(startFrame, fps, out var start) ||
                !TryFramesToTimeSpan(endFrame, fps, out var end))
            {
                continue;
            }

            var text = InlineStyleRegex().Replace(rawText, string.Empty).Replace('|', '\n').Trim();
            if (!string.IsNullOrEmpty(text))
            {
                cues.Add(new SubtitleCue(index++, start, end, text));
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }

    private static bool IsUsableFps(double fps) => double.IsFinite(fps) && fps >= 1.0 && fps <= 240.0;

    private static bool TryFramesToTimeSpan(long frame, double fps, out TimeSpan result)
    {
        var seconds = frame / fps;
        if (!double.IsFinite(seconds) || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds)
        {
            result = TimeSpan.Zero;
            return false;
        }

        result = TimeSpan.FromSeconds(seconds);
        return true;
    }
}

public sealed class SubtitleCueIndex
{
    private readonly SubtitleCue[] _cues;
    private readonly TimeSpan[] _prefixMaxEnd;

    public SubtitleCueIndex(IEnumerable<SubtitleCue> cues)
    {
        ArgumentNullException.ThrowIfNull(cues);
        _cues = cues.OrderBy(static c => c.Start).ToArray();
        _prefixMaxEnd = new TimeSpan[_cues.Length];

        var runningMax = TimeSpan.Zero;
        for (int i = 0; i < _cues.Length; i++)
        {
            if (_cues[i].End > runningMax)
            {
                runningMax = _cues[i].End;
            }

            _prefixMaxEnd[i] = runningMax;
        }
    }

    public int Count => _cues.Length;

    public int GetActiveCues(TimeSpan playbackPosition, TimeSpan offset, Span<SubtitleCue> destination)
    {
        if (_cues.Length == 0 || destination.IsEmpty)
        {
            return 0;
        }

        var effective = playbackPosition + offset;
        if (effective < TimeSpan.Zero)
        {
            effective = TimeSpan.Zero;
        }

        int lo = 0, hi = _cues.Length - 1, upper = -1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (_cues[mid].Start <= effective)
            {
                upper = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        int written = 0;
        for (int i = upper; i >= 0; i--)
        {
            if (_prefixMaxEnd[i] < effective)
            {
                break;
            }

            var cue = _cues[i];
            if (cue.End >= effective && cue.Start <= effective)
            {
                if (written < destination.Length)
                {
                    destination[written++] = cue;
                }
            }
        }

        destination[..written].Reverse();
        return written;
    }
}

public static class SubtitleSynchronizer
{
    public static IReadOnlyList<SubtitleCue> GetActiveCues(
        IReadOnlyList<SubtitleCue> sortedCues,
        TimeSpan playbackPosition,
        TimeSpan offset)
    {
        ArgumentNullException.ThrowIfNull(sortedCues);
        if (sortedCues.Count == 0)
        {
            return Array.Empty<SubtitleCue>();
        }

        var effective = playbackPosition + offset;
        if (effective < TimeSpan.Zero)
        {
            effective = TimeSpan.Zero;
        }

        // Binary search upper bound where cue.Start <= effective.
        int lo = 0, hi = sortedCues.Count - 1, upper = -1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (sortedCues[mid].Start <= effective)
            {
                upper = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        if (upper < 0)
        {
            return Array.Empty<SubtitleCue>();
        }

        List<SubtitleCue>? matches = null;
        for (int i = upper; i >= 0; i--)
        {
            var cue = sortedCues[i];
            if (cue.End >= effective && cue.Start <= effective)
            {
                matches ??= new List<SubtitleCue>(2);
                matches.Add(cue);
            }
        }

        if (matches is null)
        {
            return Array.Empty<SubtitleCue>();
        }

        matches.Reverse();
        return matches;
    }

    public static IReadOnlyList<SubtitleCue> ShiftAll(IReadOnlyList<SubtitleCue> cues, TimeSpan offset)
    {
        ArgumentNullException.ThrowIfNull(cues);
        return cues.Select(c =>
        {
            var start = c.Start + offset;
            var end = c.End + offset;
            if (start < TimeSpan.Zero)
            {
                start = TimeSpan.Zero;
            }

            if (end < start)
            {
                end = start;
            }

            return c with { Start = start, End = end };
        }).ToArray();
    }
}
