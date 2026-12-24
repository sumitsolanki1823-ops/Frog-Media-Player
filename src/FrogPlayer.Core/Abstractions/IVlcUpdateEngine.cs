namespace FrogPlayer.Core.Abstractions;

/// <summary>
/// Mirrors VLC's UpdateModel::Status state machine (include/vlc_update.h + help.hpp).
/// </summary>
public enum VlcUpdateStatus
{
    Unchecked = 0,
    Checking = 1,
    UpToDate = 2,
    NeedUpdate = 3,
    CheckFailed = 4,
    Downloading = 5,
    Verifying = 6,
    ReadyToInstall = 7,
    InstallFailed = 8,
}

/// <summary>
/// Describes a release parsed from a VLC-style status file (mirroring struct update_release_t).
/// </summary>
public sealed record VlcUpdateRelease(
    int Major,
    int Minor,
    int Revision,
    int Extra,
    string DownloadUrl,
    string Description,
    string? ExpectedSha256 = null,
    string? StatusSignatureBase64 = null,
    string? FileSignatureBase64 = null)
{
    public Version ToVersion() => new(Major, Minor, Revision, Extra);

    public string FormattedVersion =>
        Extra == 0
            ? $"{Major}.{Minor}.{Revision}"
            : $"{Major}.{Minor}.{Revision}.{Extra}";
}

public sealed record VlcUpdateDownloadProgress(
    long DownloadedBytes,
    long TotalBytes,
    double Fraction,
    double BytesPerSecond,
    TimeSpan? EstimatedRemaining);

public sealed record VlcUpdateCheckResult(
    bool Succeeded,
    VlcUpdateRelease? Release,
    string? ErrorMessage = null);

public sealed record VlcUpdateDownloadResult(
    bool Succeeded,
    string? InstallerPath,
    string? ErrorMessage = null);

/// <summary>
/// VLC-style over-the-air software updater contract (mirrors update_New / update_Check /
/// update_NeedUpgrade / update_GetRelease / update_Download in vlc_update.h).
/// </summary>
public interface IVlcUpdateEngine : IDisposable
{
    VlcUpdateRelease? LatestRelease { get; }
    bool IsPackagedStoreBuild { get; }

    Task<VlcUpdateCheckResult> CheckAsync(string statusUrl, CancellationToken cancellationToken = default);
    bool NeedUpgrade(Version currentVersion, VlcUpdateRelease? release = null);

    Task<VlcUpdateDownloadResult> DownloadAndVerifyAsync(
        VlcUpdateRelease release,
        string? destinationDirectory = null,
        IProgress<VlcUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);

    bool LaunchInstaller(string installerPath, out string? errorMessage);
}
