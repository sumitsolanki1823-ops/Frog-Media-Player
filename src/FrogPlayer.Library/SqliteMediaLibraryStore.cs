using System.Globalization;
using FrogPlayer.Domain.Media;
using Microsoft.Data.Sqlite;

namespace FrogPlayer.Library;

public enum SmartCollectionKind
{
    All = 0,
    Videos = 1,
    Audio = 2,
    ContinueWatching = 3,
    RecentlyAdded = 4,
    HdrVideos = 5,
}

public sealed record LibraryEntry(
    MediaItem Item,
    long SizeBytes,
    DateTime LastWriteUtc,
    TimeSpan ResumePosition,
    DateTime AddedUtc,
    DateTime? LastPlayedUtc);

public interface IMediaLibraryStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, IndexedFileFingerprint>> GetFingerprintsAsync(CancellationToken cancellationToken = default);
    Task UpsertRangeAsync(IEnumerable<LibraryEntry> entries, CancellationToken cancellationToken = default);
    Task RemovePathsAsync(IEnumerable<string> paths, CancellationToken cancellationToken = default);
    Task SaveWatchProgressAsync(string sourceUri, TimeSpan position, DateTime playedUtc, CancellationToken cancellationToken = default);
    Task<TimeSpan> GetWatchProgressAsync(string sourceUri, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LibraryEntry>> QueryAsync(string? searchText = null, SmartCollectionKind collection = SmartCollectionKind.All, CancellationToken cancellationToken = default);
}

public sealed class SqliteMediaLibraryStore : IMediaLibraryStore
{
    private readonly string _connectionString;

    public SqliteMediaLibraryStore(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var fullPath = Path.GetFullPath(databasePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS MediaItems (
                Id TEXT NOT NULL,
                SourceUri TEXT NOT NULL PRIMARY KEY,
                DisplayName TEXT NOT NULL,
                MediaType INTEGER NOT NULL,
                DurationTicks INTEGER NOT NULL,
                Title TEXT NULL,
                Artist TEXT NULL,
                Album TEXT NULL,
                VideoCodec TEXT NULL,
                AudioCodec TEXT NULL,
                Width INTEGER NULL,
                Height INTEGER NULL,
                IsHdr INTEGER NOT NULL DEFAULT 0,
                SizeBytes INTEGER NOT NULL,
                LastWriteUtc TEXT NOT NULL,
                ResumeTicks INTEGER NOT NULL DEFAULT 0,
                AddedUtc TEXT NOT NULL,
                LastPlayedUtc TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_MediaItems_DisplayName ON MediaItems(DisplayName);
            CREATE INDEX IF NOT EXISTS IX_MediaItems_Artist ON MediaItems(Artist);
            """;
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, IndexedFileFingerprint>> GetFingerprintsAsync(CancellationToken cancellationToken = default)
    {
        var map = new Dictionary<string, IndexedFileFingerprint>(StringComparer.OrdinalIgnoreCase);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT SourceUri, SizeBytes, LastWriteUtc FROM MediaItems;";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var path = reader.GetString(0);
            var size = reader.GetInt64(1);
            var lastWrite = DateTime.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            map[path] = new IndexedFileFingerprint(path, size, lastWrite);
        }

        return map;
    }

    public async Task UpsertRangeAsync(IEnumerable<LibraryEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = (SqliteTransaction)tx;
            cmd.CommandText = """
                INSERT INTO MediaItems (
                    Id, SourceUri, DisplayName, MediaType, DurationTicks,
                    Title, Artist, Album, VideoCodec, AudioCodec, Width, Height, IsHdr,
                    SizeBytes, LastWriteUtc, ResumeTicks, AddedUtc, LastPlayedUtc
                ) VALUES (
                    $id, $uri, $name, $type, $dur,
                    $title, $artist, $album, $vcodec, $acodec, $w, $h, $hdr,
                    $size, $lwu, $resume, $added, $played
                )
                ON CONFLICT(SourceUri) DO UPDATE SET
                    DisplayName = excluded.DisplayName,
                    MediaType = excluded.MediaType,
                    DurationTicks = excluded.DurationTicks,
                    Title = COALESCE(excluded.Title, MediaItems.Title),
                    Artist = COALESCE(excluded.Artist, MediaItems.Artist),
                    Album = COALESCE(excluded.Album, MediaItems.Album),
                    VideoCodec = COALESCE(excluded.VideoCodec, MediaItems.VideoCodec),
                    AudioCodec = COALESCE(excluded.AudioCodec, MediaItems.AudioCodec),
                    Width = COALESCE(excluded.Width, MediaItems.Width),
                    Height = COALESCE(excluded.Height, MediaItems.Height),
                    IsHdr = excluded.IsHdr,
                    SizeBytes = excluded.SizeBytes,
                    LastWriteUtc = excluded.LastWriteUtc;
                """;

            var m = entry.Item.Metadata;
            cmd.Parameters.AddWithValue("$id", entry.Item.Id.ToString("D"));
            cmd.Parameters.AddWithValue("$uri", entry.Item.SourceUri);
            cmd.Parameters.AddWithValue("$name", entry.Item.DisplayName);
            cmd.Parameters.AddWithValue("$type", (int)entry.Item.MediaType);
            cmd.Parameters.AddWithValue("$dur", entry.Item.Duration.Ticks);
            cmd.Parameters.AddWithValue("$title", (object?)m?.Title ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$artist", (object?)m?.Artist ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$album", (object?)m?.Album ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$vcodec", (object?)m?.VideoCodec ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$acodec", (object?)m?.AudioCodec ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$w", (object?)m?.Width ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$h", (object?)m?.Height ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$hdr", m?.IsHdr == true ? 1 : 0);
            cmd.Parameters.AddWithValue("$size", entry.SizeBytes);
            cmd.Parameters.AddWithValue("$lwu", entry.LastWriteUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$resume", entry.ResumePosition.Ticks);
            cmd.Parameters.AddWithValue("$added", entry.AddedUtc.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$played", (object?)entry.LastPlayedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RemovePathsAsync(IEnumerable<string> paths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var path in paths)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = (SqliteTransaction)tx;
            cmd.CommandText = "DELETE FROM MediaItems WHERE SourceUri = $uri;";
            cmd.Parameters.AddWithValue("$uri", path);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveWatchProgressAsync(string sourceUri, TimeSpan position, DateTime playedUtc, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUri);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE MediaItems
            SET ResumeTicks = $resume, LastPlayedUtc = $played
            WHERE SourceUri = $uri;
            """;
        cmd.Parameters.AddWithValue("$resume", Math.Max(0, position.Ticks));
        cmd.Parameters.AddWithValue("$played", playedUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$uri", sourceUri);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<TimeSpan> GetWatchProgressAsync(string sourceUri, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUri);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT ResumeTicks FROM MediaItems WHERE SourceUri = $uri LIMIT 1;";
        cmd.Parameters.AddWithValue("$uri", sourceUri);

        var scalar = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return scalar is long ticks && ticks > 0 ? TimeSpan.FromTicks(ticks) : TimeSpan.Zero;
    }

    public async Task<IReadOnlyList<LibraryEntry>> QueryAsync(
        string? searchText = null,
        SmartCollectionKind collection = SmartCollectionKind.All,
        CancellationToken cancellationToken = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        var where = new List<string>();
        await using var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            where.Add("(DisplayName LIKE $q OR COALESCE(Title, '') LIKE $q OR COALESCE(Artist, '') LIKE $q OR COALESCE(Album, '') LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{searchText.Trim()}%");
        }

        switch (collection)
        {
            case SmartCollectionKind.Videos:
                where.Add($"MediaType = {(int)MediaType.Video}");
                break;
            case SmartCollectionKind.Audio:
                where.Add($"MediaType = {(int)MediaType.Audio}");
                break;
            case SmartCollectionKind.ContinueWatching:
                where.Add("ResumeTicks > 0");
                break;
            case SmartCollectionKind.HdrVideos:
                where.Add("IsHdr = 1");
                break;
        }

        var whereClause = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : string.Empty;
        var orderClause = collection == SmartCollectionKind.RecentlyAdded
            ? "ORDER BY AddedUtc DESC"
            : "ORDER BY DisplayName COLLATE NOCASE ASC";

        cmd.CommandText = $"""
            SELECT Id, SourceUri, DisplayName, MediaType, DurationTicks,
                   Title, Artist, Album, VideoCodec, AudioCodec, Width, Height, IsHdr,
                   SizeBytes, LastWriteUtc, ResumeTicks, AddedUtc, LastPlayedUtc
            FROM MediaItems
            {whereClause}
            {orderClause};
            """;

        var results = new List<LibraryEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var meta = new MediaMetadata(
                Title: reader.IsDBNull(5) ? null : reader.GetString(5),
                Artist: reader.IsDBNull(6) ? null : reader.GetString(6),
                Album: reader.IsDBNull(7) ? null : reader.GetString(7),
                VideoCodec: reader.IsDBNull(8) ? null : reader.GetString(8),
                AudioCodec: reader.IsDBNull(9) ? null : reader.GetString(9),
                Width: reader.IsDBNull(10) ? null : reader.GetInt32(10),
                Height: reader.IsDBNull(11) ? null : reader.GetInt32(11),
                IsHdr: reader.GetInt32(12) == 1);

            var item = new MediaItem(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                (MediaType)reader.GetInt32(3),
                TimeSpan.FromTicks(reader.GetInt64(4)),
                meta);

            var lastWrite = DateTime.Parse(reader.GetString(14), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            var added = DateTime.Parse(reader.GetString(16), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            DateTime? played = reader.IsDBNull(17)
                ? null
                : DateTime.Parse(reader.GetString(17), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

            results.Add(new LibraryEntry(
                item,
                reader.GetInt64(13),
                lastWrite,
                TimeSpan.FromTicks(reader.GetInt64(15)),
                added,
                played));
        }

        return results;
    }
}
