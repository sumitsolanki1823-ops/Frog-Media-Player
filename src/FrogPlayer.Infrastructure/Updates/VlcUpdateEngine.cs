using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using FrogPlayer.Core.Abstractions;

namespace FrogPlayer.Infrastructure.Updates;

/// <summary>
/// VLC-inspired over-the-air updater (mirrors vlc/src/misc/update.c).
/// Fetches a tiny HTTPS status file, compares [Major, Minor, Revision, Extra],
/// streams downloads with progress/cancel, verifies SHA-256 integrity (and optional
/// RSA-SHA256 signature), deletes any corrupted/cancelled file immediately, and
/// launches the installer only when explicitly confirmed by the user.
/// </summary>
public sealed class VlcUpdateEngine : IVlcUpdateEngine
{
    public const string DefaultStatusBaseUrl =
        "https://raw.githubusercontent.com/sumitsolanki1823-ops/Frog-Media-Player/main/build/updates/status";

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string? _trustedPublicKeyPem;
    private int _disposed;

    public VlcUpdateRelease? LatestRelease { get; private set; }
    public bool IsPackagedStoreBuild { get; }

    public VlcUpdateEngine(
        HttpClient? httpClient = null,
        string? trustedPublicKeyPem = null,
        bool? isPackagedStoreBuild = null)
    {
        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("FrogPlayer-VlcUpdater/1.0");
            _httpClient.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
            _ownsHttpClient = true;
        }

        _trustedPublicKeyPem = trustedPublicKeyPem;
        IsPackagedStoreBuild = isPackagedStoreBuild ?? DetectPackagedMsixIdentity();
    }

    public async Task<VlcUpdateCheckResult> CheckAsync(string statusUrl, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (string.IsNullOrWhiteSpace(statusUrl))
        {
            return new VlcUpdateCheckResult(false, null, "Update status URL is not configured.");
        }

        LatestRelease = null;
        string resolvedUrl;
        try
        {
            resolvedUrl = VlcUpdateStatusParser.ResolveStatusUrl(statusUrl);
            if (!Uri.TryCreate(resolvedUrl, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return new VlcUpdateCheckResult(false, null, "Update status URL must use HTTPS.");
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
        {
            return new VlcUpdateCheckResult(false, null, ex.Message);
        }

        try
        {
            using var response = await _httpClient
                .GetAsync(resolvedUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return new VlcUpdateCheckResult(
                    false,
                    null,
                    $"Update server returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            if (response.Content.Headers.ContentLength is > VlcUpdateStatusParser.MaxStatusFileBytes)
            {
                return new VlcUpdateCheckResult(false, null, "Update status file is too large.");
            }

            var rawText = await ReadBoundedTextAsync(response.Content, VlcUpdateStatusParser.MaxStatusFileBytes, cancellationToken)
                .ConfigureAwait(false);

            // Optionally verify status file SHA-256 sidecar if hosted beside status-win-x64.
            var sidecarResult = await TryFetchSidecarTextAsync(resolvedUrl + ".sha256", cancellationToken).ConfigureAwait(false);
            if (sidecarResult is not null &&
                VlcUpdateCrypto.TryExtractSha256FromSidecar(sidecarResult, Path.GetFileName(new Uri(resolvedUrl).AbsolutePath), out var expectedStatusHash))
            {
                var actualStatusHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(rawText)));
                if (!string.Equals(actualStatusHash, expectedStatusHash, StringComparison.OrdinalIgnoreCase))
                {
                    return new VlcUpdateCheckResult(false, null, "Update status file failed SHA-256 verification.");
                }
            }

            var release = VlcUpdateStatusParser.Parse(rawText);
            LatestRelease = release;
            return new VlcUpdateCheckResult(true, release);
        }
        catch (OperationCanceledException)
        {
            return new VlcUpdateCheckResult(false, null, "Update check was cancelled.");
        }
        catch (InvalidDataException ex)
        {
            return new VlcUpdateCheckResult(false, null, ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return new VlcUpdateCheckResult(false, null, $"Could not reach update server: {ex.Message}");
        }
    }

    public bool NeedUpgrade(Version currentVersion, VlcUpdateRelease? release = null)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        var target = release ?? LatestRelease;
        return target is not null && VlcUpdateStatusParser.NeedUpgrade(currentVersion, target);
    }

    public async Task<VlcUpdateDownloadResult> DownloadAndVerifyAsync(
        VlcUpdateRelease release,
        string? destinationDirectory = null,
        IProgress<VlcUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (!Uri.TryCreate(release.DownloadUrl, UriKind.Absolute, out var downloadUri) ||
            !string.Equals(downloadUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return new VlcUpdateDownloadResult(false, null, "Download URL must use HTTPS.");
        }

        var safeFileName = SanitizeFileName(Path.GetFileName(downloadUri.AbsolutePath), release.FormattedVersion);
        var destDir = string.IsNullOrWhiteSpace(destinationDirectory)
            ? Path.Combine(Path.GetTempPath(), "FrogPlayerUpdates")
            : destinationDirectory;
        Directory.CreateDirectory(destDir);
        var destPath = Path.Combine(destDir, safeFileName);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, downloadUri);
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return new VlcUpdateDownloadResult(
                    false,
                    null,
                    $"Download failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            var totalBytes = response.Content.Headers.ContentLength ?? 0;
            await using (var remote = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var local = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                var timer = Stopwatch.StartNew();
                var lastReportMs = 0L;

                while (true)
                {
                    var read = await remote.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await local.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    downloaded += read;

                    if (progress is not null && (timer.ElapsedMilliseconds - lastReportMs >= 80 || (totalBytes > 0 && downloaded == totalBytes)))
                    {
                        lastReportMs = timer.ElapsedMilliseconds;
                        var secs = Math.Max(0.001, timer.Elapsed.TotalSeconds);
                        var speed = downloaded / secs;
                        var fraction = totalBytes > 0 ? Math.Clamp((double)downloaded / totalBytes, 0.0, 1.0) : 0.0;
                        var eta = totalBytes > downloaded && speed > 1
                            ? TimeSpan.FromSeconds((totalBytes - downloaded) / speed)
                            : (TimeSpan?)null;
                        progress.Report(new VlcUpdateDownloadProgress(downloaded, totalBytes, fraction, speed, eta));
                    }
                }

                await local.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            if (totalBytes > 0 && new FileInfo(destPath).Length != totalBytes)
            {
                TryDeleteFile(destPath);
                return new VlcUpdateDownloadResult(false, null, "Downloaded file is incomplete and was removed.");
            }

            // Integrity check (mirrors VLC's mandatory post-download verification & vlc_unlink on failure).
            var expectedSha256 = release.ExpectedSha256;
            if (string.IsNullOrWhiteSpace(expectedSha256))
            {
                var sidecar = await TryFetchSidecarTextAsync(release.DownloadUrl + ".sha256", cancellationToken).ConfigureAwait(false);
                if (sidecar is not null &&
                    VlcUpdateCrypto.TryExtractSha256FromSidecar(sidecar, safeFileName, out var sidecarHash))
                {
                    expectedSha256 = sidecarHash;
                }
            }

            if (string.IsNullOrWhiteSpace(expectedSha256))
            {
                TryDeleteFile(destPath);
                return new VlcUpdateDownloadResult(
                    false,
                    null,
                    "No SHA-256 integrity hash was provided for this update. The downloaded file was deleted for safety.");
            }

            var shaOk = await VlcUpdateCrypto.VerifyFileSha256Async(destPath, expectedSha256, cancellationToken).ConfigureAwait(false);
            if (!shaOk)
            {
                TryDeleteFile(destPath);
                return new VlcUpdateDownloadResult(
                    false,
                    null,
                    "Downloaded file failed SHA-256 verification (corrupted or tampered) and was deleted.");
            }

            if (!string.IsNullOrWhiteSpace(_trustedPublicKeyPem))
            {
                if (string.IsNullOrWhiteSpace(release.FileSignatureBase64))
                {
                    TryDeleteFile(destPath);
                    return new VlcUpdateDownloadResult(
                        false,
                        null,
                        "Update signature is missing. The downloaded file was deleted.");
                }

                var sigOk = await VlcUpdateCrypto
                    .VerifyFileRsaSignatureAsync(destPath, release.FileSignatureBase64, _trustedPublicKeyPem, cancellationToken)
                    .ConfigureAwait(false);
                if (!sigOk)
                {
                    TryDeleteFile(destPath);
                    return new VlcUpdateDownloadResult(
                        false,
                        null,
                        "Downloaded file failed RSA-SHA256 signature verification and was deleted.");
                }
            }

            return new VlcUpdateDownloadResult(true, destPath);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(destPath);
            return new VlcUpdateDownloadResult(false, null, "Download cancelled.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            TryDeleteFile(destPath);
            return new VlcUpdateDownloadResult(false, null, $"Download failed: {ex.Message}");
        }
    }

    public bool LaunchInstaller(string installerPath, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
        {
            errorMessage = "Installer file was not found on disk.";
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = installerPath,
                WorkingDirectory = Path.GetDirectoryName(installerPath),
                UseShellExecute = true,
            };
            Process.Start(startInfo);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = $"Failed to launch installer: {ex.Message}";
            return false;
        }
    }

    private async Task<string?> TryFetchSidecarTextAsync(string sidecarUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var resp = await _httpClient
                .GetAsync(sidecarUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            return await ReadBoundedTextAsync(resp.Content, 4096, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    private static async Task<string> ReadBoundedTextAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var bufferStream = new MemoryStream();
        var chunk = new byte[4096];
        int total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total >= maxBytes)
            {
                throw new InvalidDataException("Update metadata exceeded the maximum allowed size.");
            }

            bufferStream.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(bufferStream.ToArray());
    }

    private static string SanitizeFileName(string? candidate, string version)
    {
        var name = string.IsNullOrWhiteSpace(candidate)
            ? $"setup-frogplayer-{version}-win64.exe"
            : Path.GetFileName(candidate);

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            name += ".exe";
        }

        return name;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup matching VLC's vlc_unlink.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup matching VLC's vlc_unlink.
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, [Out] char[]? packageFullName);

    private static bool DetectPackagedMsixIdentity()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            int length = 0;
            const int appModelErrorNoPackage = 15700;
            return GetCurrentPackageFullName(ref length, null) != appModelErrorNoPackage;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
