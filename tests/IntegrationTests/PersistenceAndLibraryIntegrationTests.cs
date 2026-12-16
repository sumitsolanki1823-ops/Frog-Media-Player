using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Infrastructure.Processes;
using FrogPlayer.Library;
using FrogPlayer.Playlists;
using FrogPlayer.Settings;
using Xunit;

namespace FrogPlayer.IntegrationTests;

public sealed class PersistenceAndLibraryIntegrationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogPlayerTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task JsonSettingsStore_SaveAndLoad_RoundTripsAndClampsValues()
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "settings.json");
        var store = new JsonSettingsStore(path);

        await store.SaveAsync(new AppSettings
        {
            Theme = "FrogEmerald",
            Volume = 2.5, // should clamp to 2.0 (VLC-style 200% boost ceiling)
            DefaultPlaybackSpeed = 10.0, // should clamp to 4.0
        });

        var loaded = await store.LoadAsync();
        Assert.Equal("FrogEmerald", loaded.Theme);
        Assert.Equal(2.0, loaded.Volume);
        Assert.Equal(4.0, loaded.DefaultPlaybackSpeed);
    }

    [Fact]
    public async Task IncrementalLibraryScanner_DetectsNewAndRemovedFiles()
    {
        Directory.CreateDirectory(_tempDir);
        var videoFile = Path.Combine(_tempDir, "clip.mp4");
        await File.WriteAllBytesAsync(videoFile, [1, 2, 3, 4]);
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "notes.txt"), "ignored");

        var scanner = new IncrementalLibraryScanner();
        var diff1 = await scanner.ScanFolderAsync(_tempDir, new Dictionary<string, IndexedFileFingerprint>());

        Assert.Single(diff1.AddedOrUpdated);
        Assert.Equal(MediaType.Video, diff1.AddedOrUpdated[0].MediaType);

        var info = new FileInfo(videoFile);
        var existing = new Dictionary<string, IndexedFileFingerprint>(StringComparer.OrdinalIgnoreCase)
        {
            [Path.GetFullPath(videoFile)] = new(Path.GetFullPath(videoFile), info.Length, info.LastWriteTimeUtc),
            [Path.Combine(_tempDir, "deleted.mkv")] = new(Path.Combine(_tempDir, "deleted.mkv"), 10, DateTime.UtcNow),
        };

        var diff2 = await scanner.ScanFolderAsync(_tempDir, existing);
        Assert.Empty(diff2.AddedOrUpdated);
        Assert.Equal(1, diff2.UnchangedCount);
        Assert.Single(diff2.RemovedPaths);
    }

    [Fact]
    public void PathSanitizer_RejectsDirectoryTraversal()
    {
        var result = PathSanitizer.ResolveInsideRoot(_tempDir, @"..\..\Windows\System32\cmd.exe");
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void M3uSerializer_RoundTripsAndFiltersUnsafeSchemes()
    {
        var raw = "#EXTM3U\n#EXTINF:120,Safe Song\nsong.flac\n#EXTINF:10,Unsafe\njavascript:alert(1)\n";
        var parsed = M3uPlaylistSerializer.Parse(raw, _tempDir);

        Assert.Single(parsed);
        Assert.Equal("Safe Song", parsed[0].DisplayName);

        var serialized = M3uPlaylistSerializer.Serialize(parsed);
        Assert.Contains("#EXTM3U", serialized);
        Assert.Contains("Safe Song", serialized);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
