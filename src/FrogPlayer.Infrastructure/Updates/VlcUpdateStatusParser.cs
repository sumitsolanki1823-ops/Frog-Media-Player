using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using FrogPlayer.Core.Abstractions;

namespace FrogPlayer.Infrastructure.Updates;

/// <summary>
/// Parses VLC-style plain-text status files (mirroring GetUpdateFile in vlc/src/misc/update.c).
/// Format:
///   Line 1: X.Y.Z or X.Y.Z.E
///   Line 2: HTTPS download URL
///   Optional metadata lines before description: SHA256: &lt;64 hex&gt;, SIG: &lt;base64&gt;
///   Remaining text: non-empty release description
/// </summary>
public static partial class VlcUpdateStatusParser
{
    public const int MaxStatusFileBytes = 65535; // Mirrors VLC's UINT16_MAX guard in update.c.

    public static string GetArchitectureSuffix() =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? "-win-arm64"
            : "-win-x64";

    public static string ResolveStatusUrl(string configuredUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredUrl);
        var trimmed = configuredUrl.Trim();
        var suffix = GetArchitectureSuffix();

        // Allow passing either the base URL (e.g. .../status) or an explicit arch file (.../status-win-x64).
        if (trimmed.EndsWith("-win-x64", StringComparison.OrdinalIgnoreCase) ||
            trimmed.EndsWith("-win-arm64", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        return trimmed + suffix;
    }

    public static VlcUpdateRelease Parse(string rawContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawContent);
        if (System.Text.Encoding.UTF8.GetByteCount(rawContent) >= MaxStatusFileBytes)
        {
            throw new InvalidDataException("Update status file exceeds maximum allowed size (64 KiB).");
        }

        var normalized = rawContent.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');
        if (lines.Length < 3)
        {
            throw new InvalidDataException("Update status file is incomplete (expected version, URL, and description).");
        }

        var versionLine = lines[0].Trim();
        if (!TryParseVersion(versionLine, out var major, out var minor, out var revision, out var extra))
        {
            throw new InvalidDataException($"Update version '{versionLine}' is improperly formatted.");
        }

        var urlLine = lines[1].Trim();
        if (!Uri.TryCreate(urlLine, UriKind.Absolute, out var downloadUri) ||
            !string.Equals(downloadUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Update download URL must be a valid HTTPS address.");
        }

        string? expectedSha256 = null;
        string? fileSignature = null;
        int descStartIndex = 2;

        while (descStartIndex < lines.Length)
        {
            var line = lines[descStartIndex].Trim();
            if (line.Length == 0)
            {
                descStartIndex++;
                continue;
            }

            if (line.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
            {
                var candidate = line["SHA256:".Length..].Trim();
                if (!Sha256HexRegex().IsMatch(candidate))
                {
                    throw new InvalidDataException("Update status file contains a malformed SHA-256 digest.");
                }

                expectedSha256 = candidate.ToUpperInvariant();
                descStartIndex++;
                continue;
            }

            if (line.StartsWith("SIG:", StringComparison.OrdinalIgnoreCase))
            {
                var candidate = line["SIG:".Length..].Trim();
                if (candidate.Length == 0)
                {
                    throw new InvalidDataException("Update status file contains an empty signature header.");
                }

                fileSignature = candidate;
                descStartIndex++;
                continue;
            }

            break;
        }

        var description = string.Join(Environment.NewLine, lines[descStartIndex..]).Trim();
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new InvalidDataException("Update status file is missing a release description.");
        }

        return new VlcUpdateRelease(
            major,
            minor,
            revision,
            extra,
            downloadUri.AbsoluteUri,
            description,
            expectedSha256,
            FileSignatureBase64: fileSignature);
    }

    public static bool TryParseVersion(string text, out int major, out int minor, out int revision, out int extra)
    {
        major = minor = revision = extra = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split('.');
        if (parts.Length is not (3 or 4))
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minor) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out revision))
        {
            return false;
        }

        if (parts.Length == 4 &&
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out extra))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Element-by-element version comparison matching VLC's update_NeedUpgrade() in src/misc/update.c.
    /// </summary>
    public static bool NeedUpgrade(Version currentVersion, VlcUpdateRelease release)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        ArgumentNullException.ThrowIfNull(release);

        int[] current =
        [
            Math.Max(0, currentVersion.Major),
            Math.Max(0, currentVersion.Minor),
            Math.Max(0, currentVersion.Build),
            Math.Max(0, currentVersion.Revision),
        ];

        int[] latest =
        [
            release.Major,
            release.Minor,
            release.Revision,
            release.Extra,
        ];

        for (int i = 0; i < latest.Length; i++)
        {
            if (latest[i] > current[i])
            {
                return true;
            }

            if (latest[i] < current[i])
            {
                return false;
            }
        }

        return false;
    }

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256HexRegex();
}
