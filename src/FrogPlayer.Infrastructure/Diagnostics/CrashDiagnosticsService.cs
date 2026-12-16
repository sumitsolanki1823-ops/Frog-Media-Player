using System.Globalization;
using System.Runtime.InteropServices;

namespace FrogPlayer.Infrastructure.Diagnostics;

public sealed class CrashDiagnosticsService
{
    private readonly string _logDirectory;

    public CrashDiagnosticsService(string? logDirectory = null)
    {
        _logDirectory = Path.GetFullPath(logDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer",
            "logs"));
    }

    public async Task<string> WriteCrashReportAsync(string source, Exception exception, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(exception);

        Directory.CreateDirectory(_logDirectory);
        var fileName = string.Create(CultureInfo.InvariantCulture, $"crash_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.log");
        var filePath = Path.Combine(_logDirectory, fileName);

        var report = string.Create(CultureInfo.InvariantCulture, $"""
            Frog Player Diagnostic Snapshot
            TimestampUtc: {DateTime.UtcNow:O}
            Source: {source}
            OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
            Runtime: {RuntimeInformation.FrameworkDescription}
            ExceptionType: {exception.GetType().FullName}
            Message: {exception.Message}
            StackTrace:
            {exception.StackTrace}
            """);

        await File.WriteAllTextAsync(filePath, report, cancellationToken).ConfigureAwait(false);
        PruneOldLogs(maxFilesToKeep: 10);
        return filePath;
    }

    private void PruneOldLogs(int maxFilesToKeep)
    {
        var files = new DirectoryInfo(_logDirectory)
            .GetFiles("crash_*.log")
            .OrderByDescending(static f => f.CreationTimeUtc)
            .Skip(maxFilesToKeep);

        foreach (var file in files)
        {
            try
            {
                file.Delete();
            }
            catch (IOException)
            {
                // Ignore locked files during cleanup.
            }
        }
    }
}
