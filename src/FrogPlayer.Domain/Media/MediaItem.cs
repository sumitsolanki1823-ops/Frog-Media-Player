namespace FrogPlayer.Domain.Media;

public enum MediaType
{
    Unknown = 0,
    Video = 1,
    Audio = 2,
    Stream = 3,
}

public sealed record MediaMetadata(
    string? Title = null,
    string? Artist = null,
    string? Album = null,
    int? TrackNumber = null,
    int? Year = null,
    string? VideoCodec = null,
    string? AudioCodec = null,
    int? Width = null,
    int? Height = null,
    double? FrameRate = null,
    double? ReplayGainTrackDb = null,
    double? ReplayGainAlbumDb = null,
    bool IsHdr = false);

public sealed record ChapterMarker(
    int Index,
    string Title,
    TimeSpan Start,
    TimeSpan End);

public sealed record MediaItem(
    Guid Id,
    string SourceUri,
    string DisplayName,
    MediaType MediaType,
    TimeSpan Duration,
    MediaMetadata? Metadata = null,
    IReadOnlyList<ChapterMarker>? Chapters = null,
    string? AudioSlaveUri = null,
    string? QualityLabel = null)
{
    public static MediaItem FromPath(string path, MediaType mediaType, TimeSpan? duration = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = path;
        }

        return new MediaItem(Guid.NewGuid(), path, name, mediaType, duration ?? TimeSpan.Zero);
    }
}
