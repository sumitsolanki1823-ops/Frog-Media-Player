using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FrogPlayer.Infrastructure.Updates;

public interface IUpdateManifestClient
{
    Task<UpdateManifest> GetAsync(string manifestUrl, CancellationToken cancellationToken);
}

public interface IUpdateDownloadManager
{
    Task<string> DownloadAsync(
        UpdateManifest manifest,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken);
}

public interface IUpdateIntegrityVerifier
{
    Task VerifySha256Async(string filePath, string expectedSha256, CancellationToken cancellationToken);
    Task VerifyAuthenticodeAsync(string filePath, string expectedPublisher, CancellationToken cancellationToken);
}

public interface IUpdateInstallerManager
{
    Task<int> InstallAsync(string installerPath, CancellationToken cancellationToken);
}

public sealed class UpdateManifestClient : IUpdateManifestClient
{
    private readonly HttpClient _httpClient;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public UpdateManifestClient(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("FrogPlayer-Updater/1");
    }

    public async Task<UpdateManifest> GetAsync(string manifestUrl, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestUrl);
        using var response = await _httpClient.GetAsync(manifestUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"Update server returned HTTP {(int)response.StatusCode}.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var manifest = await JsonSerializer.DeserializeAsync<UpdateManifest>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);

        if (manifest is null ||
            manifest.AppId != "com.frogplayer.desktop" ||
            !Version.TryParse(manifest.LatestVersion, out _) ||
            !Uri.TryCreate(manifest.DownloadUrl, UriKind.Absolute, out var downloadUri) ||
            downloadUri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(manifest.Sha256) ||
            manifest.Sha256.Length != 64)
        {
            throw new InvalidDataException("The update manifest is invalid or not for Frog Player.");
        }

        return manifest;
    }
}

public sealed class UpdateDownloadManager : IUpdateDownloadManager
{
    private readonly HttpClient _httpClient;

    public UpdateDownloadManager(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<string> DownloadAsync(
        UpdateManifest manifest,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var updatesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer",
            "Updates");
        Directory.CreateDirectory(updatesDirectory);

        var fileName = $"FrogPlayer-Setup-{manifest.LatestVersion}.exe";
        var destination = Path.Combine(updatesDirectory, fileName);
        var partial = destination + ".part";

        long existingLength = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        using var request = new HttpRequestMessage(HttpMethod.Get, manifest.DownloadUrl);
        if (existingLength > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existingLength, null);
        }

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Update download failed with HTTP {(int)response.StatusCode}.");
        }

        bool append = existingLength > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        if (existingLength > 0 && !append)
        {
            existingLength = 0;
            File.Delete(partial);
        }

        var total = manifest.FileSize > 0
            ? manifest.FileSize
            : response.Content.Headers.ContentLength.GetValueOrDefault(existingLength);
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = new FileStream(partial, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);

        var buffer = new byte[81920];
        long downloaded = existingLength;
        var started = Stopwatch.StartNew();
        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            downloaded += read;

            var elapsed = started.Elapsed.TotalSeconds;
            var bytesPerSecond = elapsed > 0 ? (downloaded - existingLength) / elapsed : 0;
            var remainingBytes = total > downloaded ? total - downloaded : 0;
            var percent = total > 0 ? downloaded * 100d / total : 0;
            progress?.Report(new UpdateDownloadProgress(
                downloaded,
                total,
                percent,
                bytesPerSecond,
                bytesPerSecond > 0 ? TimeSpan.FromSeconds(remainingBytes / bytesPerSecond) : null));
        }

        await target.FlushAsync(cancellationToken).ConfigureAwait(false);
        target.Close();

        if (total > 0 && new FileInfo(partial).Length != total)
        {
            throw new IOException("The update download is incomplete.");
        }

        File.Move(partial, destination, overwrite: true);
        return destination;
    }
}

public sealed class UpdateIntegrityVerifier : IUpdateIntegrityVerifier
{
    public async Task VerifySha256Async(string filePath, string expectedSha256, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSha256);
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        var actual = Convert.ToHexString(hash);
        if (!actual.Equals(expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Checksum mismatch. The downloaded installer is corrupted or tampered.");
        }
    }

    public Task VerifyAuthenticodeAsync(string filePath, string expectedPublisher, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedPublisher);
        cancellationToken.ThrowIfCancellationRequested();

        X509Certificate2 certificate;
        try
        {
            certificate = (X509Certificate2)X509Certificate.CreateFromSignedFile(filePath);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("The installer has no valid Authenticode digital signature.", ex);
        }

        using (certificate)
        {
            var publisher = certificate.GetNameInfo(X509NameType.SimpleName, false);
            if (!publisher.Contains(expectedPublisher, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Signed publisher '{publisher}' does not match the expected publisher '{expectedPublisher}'.");
            }

            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
            chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
            if (!chain.Build(certificate))
            {
                throw new InvalidDataException("The installer signature certificate chain could not be verified.");
            }
        }

        return Task.CompletedTask;
    }
}

public sealed class UpdateInstallerManager : IUpdateInstallerManager
{
    public async Task<int> InstallAsync(string installerPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installerPath);
        if (!File.Exists(installerPath))
        {
            throw new FileNotFoundException("Downloaded installer was not found.", installerPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = installerPath,
            WorkingDirectory = Path.GetDirectoryName(installerPath),
            UseShellExecute = true,
            Arguments = "/S /RESTART=1",
        };
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The installer process could not be started.");
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode;
    }
}

public sealed class UpdateHistoryStore : IDisposable
{
    private readonly string _historyPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public UpdateHistoryStore(string? historyPath = null)
    {
        _historyPath = historyPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer",
            "update-history.json");
    }

    public async Task<IReadOnlyList<UpdateHistoryEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_historyPath))
            {
                return Array.Empty<UpdateHistoryEntry>();
            }
            await using var stream = File.OpenRead(_historyPath);
            return await JsonSerializer.DeserializeAsync<IReadOnlyList<UpdateHistoryEntry>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false) ?? Array.Empty<UpdateHistoryEntry>();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AppendAsync(UpdateHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = new List<UpdateHistoryEntry>();
            if (File.Exists(_historyPath))
            {
                await using var read = File.OpenRead(_historyPath);
                var existing = await JsonSerializer.DeserializeAsync<IReadOnlyList<UpdateHistoryEntry>>(read, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);
                if (existing is not null)
                {
                    entries.AddRange(existing);
                }
            }

            entries.Insert(0, entry);
            var directory = Path.GetDirectoryName(_historyPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            await using var write = File.Create(_historyPath);
            await JsonSerializer.SerializeAsync(write, entries, JsonOptions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}

public sealed class UpdateService
{
    private readonly IUpdateManifestClient _manifestClient;
    private readonly IUpdateDownloadManager _downloadManager;
    private readonly IUpdateIntegrityVerifier _integrityVerifier;
    private readonly IUpdateInstallerManager _installerManager;
    private readonly UpdateHistoryStore _historyStore;

    public UpdateService(
        IUpdateManifestClient manifestClient,
        IUpdateDownloadManager downloadManager,
        IUpdateIntegrityVerifier integrityVerifier,
        IUpdateInstallerManager installerManager,
        UpdateHistoryStore historyStore)
    {
        _manifestClient = manifestClient;
        _downloadManager = downloadManager;
        _integrityVerifier = integrityVerifier;
        _installerManager = installerManager;
        _historyStore = historyStore;
    }

    public async Task<UpdateAvailability?> CheckAsync(
        string manifestUrl,
        Version installedVersion,
        string? dismissedVersion,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestUrl);
        ArgumentNullException.ThrowIfNull(installedVersion);
        var manifest = await _manifestClient.GetAsync(manifestUrl, cancellationToken).ConfigureAwait(false);
        if (!Version.TryParse(manifest.LatestVersion, out var latest))
        {
            throw new InvalidDataException("The manifest contains an invalid latest version.");
        }

        var availability = new UpdateAvailability(manifest, installedVersion, latest);
        if (!availability.IsUpdateAvailable ||
            string.Equals(dismissedVersion, manifest.LatestVersion, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return availability;
    }

    public async Task<string> DownloadAndVerifyAsync(
        UpdateAvailability update,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        var downloaded = await _downloadManager.DownloadAsync(update.Manifest, progress, cancellationToken).ConfigureAwait(false);
        await _integrityVerifier.VerifySha256Async(downloaded, update.Manifest.Sha256, cancellationToken).ConfigureAwait(false);
        await _integrityVerifier.VerifyAuthenticodeAsync(downloaded, update.Manifest.ExpectedPublisher, cancellationToken).ConfigureAwait(false);
        await _historyStore.AppendAsync(new UpdateHistoryEntry(
            update.InstalledVersion.ToString(),
            update.LatestVersion.ToString(),
            DateTimeOffset.Now,
            null,
            "Verified",
            null), cancellationToken).ConfigureAwait(false);
        return downloaded;
    }

    public async Task InstallAsync(UpdateAvailability update, string installerPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrWhiteSpace(installerPath);
        var exitCode = await _installerManager.InstallAsync(installerPath, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            await _historyStore.AppendAsync(new UpdateHistoryEntry(
                update.InstalledVersion.ToString(),
                update.LatestVersion.ToString(),
                DateTimeOffset.Now,
                null,
                "Failed",
                $"Installer exited with code {exitCode}."), cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"The installer failed with exit code {exitCode}.");
        }

        await _historyStore.AppendAsync(new UpdateHistoryEntry(
            update.InstalledVersion.ToString(),
            update.LatestVersion.ToString(),
            DateTimeOffset.Now,
            DateTimeOffset.Now,
            "Installed",
            null), cancellationToken).ConfigureAwait(false);
    }
}
