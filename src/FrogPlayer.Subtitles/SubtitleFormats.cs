using System.IO;

namespace FrogPlayer.Subtitles;

/// <summary>
/// Classifies external subtitle containers so the native LibVLC renderer and the
/// managed parsers agree on what can be loaded without silently failing.
/// </summary>
public static class SubtitleFormats
{
    /// <summary>Formats LibVLC accepts as an external subtitle slave, including image-based tracks.</summary>
    public static readonly string[] NativeExtensions =
    [
        ".srt", ".vtt", ".ass", ".ssa", ".sub", ".smi", ".ttml", ".dfxp", ".sup", ".idx",
    ];

    /// <summary>Formats Frog Player can parse itself when the native renderer refuses a file.</summary>
    public static readonly string[] ParsedExtensions = [".srt", ".vtt", ".ass", ".ssa", ".sub"];

    /// <summary>
    /// Sidecar probe order next to the media file. VobSub indexes come before raw
    /// <c>.sub</c> payloads so a paired <c>.idx</c>/<c>.sub</c> set loads as one track.
    /// </summary>
    public static readonly string[] SidecarExtensions =
    [
        ".srt", ".vtt", ".ass", ".ssa", ".idx", ".sub", ".smi", ".ttml", ".dfxp", ".sup",
    ];

    /// <summary>True when <paramref name="path"/> ends in a format the native renderer supports.</summary>
    public static bool IsSupported(string path) => HasAny(path, NativeExtensions);

    /// <summary>True when <paramref name="path"/> ends in a format the managed parsers support.</summary>
    public static bool IsParsed(string path) => HasAny(path, ParsedExtensions);

    /// <summary>
    /// Returns a user-facing warning for subtitle files that are likely to fail, or
    /// <see langword="null"/> when the format looks complete. Never throws.
    /// </summary>
    public static string? GetLoadWarning(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (string.Equals(Path.GetExtension(path), ".idx", StringComparison.OrdinalIgnoreCase))
        {
            var companion = Path.ChangeExtension(path, ".sub");
            if (!File.Exists(companion))
            {
                return $"VobSub index needs a companion '{Path.GetFileName(companion)}' in the same folder.";
            }
        }

        return null;
    }

    private static bool HasAny(string path, string[] extensions)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        foreach (var candidate in extensions)
        {
            if (string.Equals(extension, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Outcome of loading an external subtitle file, carrying a user-facing warning when any.</summary>
public readonly record struct SubtitleLoadResult(bool Success, string? Warning = null)
{
    public static SubtitleLoadResult Loaded(string? warning = null) => new(true, warning);

    public static SubtitleLoadResult Skipped(string warning) => new(false, warning);
}
