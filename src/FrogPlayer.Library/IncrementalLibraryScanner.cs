using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;

namespace FrogPlayer.Library;

public sealed record IndexedFileFingerprint(string FullPath, long SizeBytes, DateTime LastWriteUtc);

public sealed record LibraryScanDiff(
    IReadOnlyList<MediaItem> AddedOrUpdated,
    IReadOnlyList<string> RemovedPaths,
    int UnchangedCount);

public interface IMediaLibraryScanner
{
    Task<LibraryScanDiff> ScanFolderAsync(
        string rootFolder,
        IReadOnlyDictionary<string, IndexedFileFingerprint> existingIndex,
        CancellationToken cancellationToken = default);
}

public sealed class IncrementalLibraryScanner : IMediaLibraryScanner
{
    public Task<LibraryScanDiff> ScanFolderAsync(
        string rootFolder,
        IReadOnlyDictionary<string, IndexedFileFingerprint> existingIndex,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);
        ArgumentNullException.ThrowIfNull(existingIndex);

        var fullRoot = Path.GetFullPath(rootFolder);
        if (!Directory.Exists(fullRoot))
        {
            return Task.FromResult(new LibraryScanDiff(Array.Empty<MediaItem>(), existingIndex.Keys.ToArray(), 0));
        }

        var addedOrUpdated = new List<MediaItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unchanged = 0;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.Hidden,
        };

        foreach (var file in Directory.EnumerateFiles(fullRoot, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var mediaType = MediaFileExtensions.ClassifyExtension(file);
            if (mediaType == MediaType.Unknown)
            {
                continue;
            }

            var canonical = Path.GetFullPath(file);
            seen.Add(canonical);
            var info = new FileInfo(canonical);

            if (existingIndex.TryGetValue(canonical, out var prior) &&
                prior.SizeBytes == info.Length &&
                prior.LastWriteUtc == info.LastWriteTimeUtc)
            {
                unchanged++;
                continue;
            }

            addedOrUpdated.Add(MediaItem.FromPath(canonical, mediaType));
        }

        var removed = existingIndex.Keys.Where(k => !seen.Contains(k)).ToArray();
        return Task.FromResult(new LibraryScanDiff(addedOrUpdated, removed, unchanged));
    }
}
