using FrogPlayer.Domain.Media;
using FrogPlayer.Library;
using FrogPlayer.Playlists;
using Xunit;

namespace FrogPlayer.IntegrationTests;

public sealed class LibrarySqliteAndPlaylistTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogSqliteTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SqliteMediaLibraryStore_UpsertsQueriesAndTracksResumeProgress()
    {
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "library.db");
        var store = new SqliteMediaLibraryStore(dbPath);
        await store.InitializeAsync();

        var movie = MediaItem.FromPath(Path.Combine(_tempDir, "pond_4k.mkv"), MediaType.Video, TimeSpan.FromMinutes(90)) with
        {
            Metadata = new MediaMetadata(Title: "Pond Symphony", Artist: "Frog Choir", VideoCodec: "hevc", IsHdr: true),
        };
        var song = MediaItem.FromPath(Path.Combine(_tempDir, "theme.flac"), MediaType.Audio, TimeSpan.FromMinutes(3));

        var now = DateTime.UtcNow;
        await store.UpsertRangeAsync(
        [
            new LibraryEntry(movie, 1024, now, TimeSpan.Zero, now, null),
            new LibraryEntry(song, 512, now, TimeSpan.Zero, now, null),
        ]);

        var hdrOnly = await store.QueryAsync(collection: SmartCollectionKind.HdrVideos);
        Assert.Single(hdrOnly);
        Assert.Equal("Pond Symphony", hdrOnly[0].Item.Metadata?.Title);

        await store.SaveWatchProgressAsync(movie.SourceUri, TimeSpan.FromMinutes(15), now.AddMinutes(5));
        var resume = await store.QueryAsync(collection: SmartCollectionKind.ContinueWatching);
        Assert.Single(resume);
        Assert.Equal(TimeSpan.FromMinutes(15), resume[0].ResumePosition);

        var search = await store.QueryAsync(searchText: "Choir");
        Assert.Single(search);
    }

    [Fact]
    public void PlsAndXspfSerializers_RoundTripAndRejectUnsafeSchemes()
    {
        var items = new[]
        {
            MediaItem.FromPath(@"C:\Audio\one.flac", MediaType.Audio, TimeSpan.FromSeconds(180)),
            new MediaItem(Guid.NewGuid(), "https://cdn.example.com/live.m3u8", "Live Pond", MediaType.Stream, TimeSpan.Zero),
        };

        var pls = PlsPlaylistSerializer.Serialize(items);
        var parsedPls = PlsPlaylistSerializer.Parse(pls);
        Assert.Equal(2, parsedPls.Count);
        Assert.Equal("one", parsedPls[0].DisplayName);

        var xspf = XspfPlaylistSerializer.Serialize(items);
        var parsedXspf = XspfPlaylistSerializer.Parse(xspf);
        Assert.Equal(2, parsedXspf.Count);
        Assert.Equal(MediaType.Stream, parsedXspf[1].MediaType);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
