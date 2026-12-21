using System.Text.Json.Serialization;

namespace FrogPlayer.Infrastructure.Updates;

public sealed record UpdateManifest
{
    [JsonPropertyName("appId")] public string AppId { get; init; } = "com.frogplayer.desktop";
    [JsonPropertyName("product")] public string Product { get; init; } = "Frog Player";
    [JsonPropertyName("channel")] public string Channel { get; init; } = "stable";
    [JsonPropertyName("latestVersion")] public string LatestVersion { get; init; } = string.Empty;
    [JsonPropertyName("minimumSupportedVersion")] public string? MinimumSupportedVersion { get; init; }
    [JsonPropertyName("releaseDate")] public string? ReleaseDate { get; init; }
    [JsonPropertyName("mandatory")] public bool Mandatory { get; init; }
    [JsonPropertyName("releaseNotes")] public IReadOnlyList<string> ReleaseNotes { get; init; } = Array.Empty<string>();
    [JsonPropertyName("downloadUrl")] public string DownloadUrl { get; init; } = string.Empty;
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = string.Empty;
    [JsonPropertyName("fileSize")] public long FileSize { get; init; }
    [JsonPropertyName("expectedPublisher")] public string ExpectedPublisher { get; init; } = "FrogPlayer Studio";
    [JsonPropertyName("releasePageUrl")] public string? ReleasePageUrl { get; init; }
}

public sealed record UpdateAvailability(
    UpdateManifest Manifest,
    Version InstalledVersion,
    Version LatestVersion)
{
    public bool IsUpdateAvailable => LatestVersion > InstalledVersion;
}

public sealed record UpdateDownloadProgress(
    long DownloadedBytes,
    long TotalBytes,
    double Percent,
    double BytesPerSecond,
    TimeSpan? EstimatedRemaining);

public sealed record UpdateHistoryEntry(
    string PreviousVersion,
    string NewVersion,
    DateTimeOffset DownloadDate,
    DateTimeOffset? InstallationDate,
    string Status,
    string? FailureReason);
