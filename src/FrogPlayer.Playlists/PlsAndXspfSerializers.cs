using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;

namespace FrogPlayer.Playlists;

public static class PlsPlaylistSerializer
{
    public static IReadOnlyList<MediaItem> Parse(string content, string? baseDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<MediaItem>();
        }

        var files = new Dictionary<int, string>();
        var titles = new Dictionary<int, string>();
        var lengths = new Dictionary<int, TimeSpan>();

        foreach (var rawLine in content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = rawLine.Trim();
            var eqIdx = line.IndexOf('=', StringComparison.Ordinal);
            if (eqIdx <= 0)
            {
                continue;
            }

            var key = line[..eqIdx].Trim();
            var val = line[(eqIdx + 1)..].Trim();

            if (key.StartsWith("File", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(key[4..], CultureInfo.InvariantCulture, out var fileIndex))
            {
                files[fileIndex] = val;
            }
            else if (key.StartsWith("Title", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(key[5..], CultureInfo.InvariantCulture, out var titleIndex))
            {
                titles[titleIndex] = val;
            }
            else if (key.StartsWith("Length", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(key[6..], CultureInfo.InvariantCulture, out var lenIndex) &&
                     double.TryParse(val, CultureInfo.InvariantCulture, out var seconds) &&
                     seconds > 0)
            {
                lengths[lenIndex] = TimeSpan.FromSeconds(seconds);
            }
        }

        var results = new List<MediaItem>(files.Count);
        foreach (var (idx, rawPath) in files.OrderBy(static kv => kv.Key))
        {
            if (rawPath.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                rawPath.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var resolved = Uri.TryCreate(rawPath, UriKind.Absolute, out var uri)
                ? rawPath
                : (!string.IsNullOrWhiteSpace(baseDirectory) ? Path.GetFullPath(Path.Combine(baseDirectory, rawPath)) : rawPath);

            var type = uri is not null && (uri.Scheme is "http" or "https" or "rtsp")
                ? MediaType.Stream
                : MediaFileExtensions.ClassifyExtension(resolved);

            var title = titles.TryGetValue(idx, out var t) && !string.IsNullOrWhiteSpace(t)
                ? t
                : Path.GetFileNameWithoutExtension(resolved);

            var duration = lengths.TryGetValue(idx, out var dur) ? dur : TimeSpan.Zero;
            results.Add(new MediaItem(Guid.NewGuid(), resolved, title, type, duration));
        }

        return results;
    }

    public static string Serialize(IEnumerable<MediaItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        var sb = new StringBuilder();
        sb.AppendLine("[playlist]");

        for (int i = 0; i < list.Count; i++)
        {
            var n = i + 1;
            var item = list[i];
            var sec = item.Duration > TimeSpan.Zero ? (int)Math.Round(item.Duration.TotalSeconds) : -1;
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"File{n}={item.SourceUri}"));
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Title{n}={item.DisplayName}"));
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Length{n}={sec}"));
        }

        sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"NumberOfEntries={list.Count}"));
        sb.AppendLine("Version=2");
        return sb.ToString();
    }
}

public static class XspfPlaylistSerializer
{
    private static readonly XNamespace XspfNs = "http://xspf.org/ns/0/";

    public static IReadOnlyList<MediaItem> Parse(string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
        {
            return Array.Empty<MediaItem>();
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };

        using var stringReader = new StringReader(xmlContent);
        using var xmlReader = XmlReader.Create(stringReader, settings);
        var doc = XDocument.Load(xmlReader);
        var tracks = doc.Descendants().Where(static e => e.Name.LocalName == "track");

        var items = new List<MediaItem>();
        foreach (var track in tracks)
        {
            var location = track.Elements().FirstOrDefault(static e => e.Name.LocalName == "location")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(location) ||
                location.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                location.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var title = track.Elements().FirstOrDefault(static e => e.Name.LocalName == "title")?.Value?.Trim();
            var durationMsText = track.Elements().FirstOrDefault(static e => e.Name.LocalName == "duration")?.Value?.Trim();
            var duration = long.TryParse(durationMsText, CultureInfo.InvariantCulture, out var ms) && ms > 0
                ? TimeSpan.FromMilliseconds(ms)
                : TimeSpan.Zero;

            var type = Uri.TryCreate(location, UriKind.Absolute, out var uri) && (uri.Scheme is "http" or "https" or "rtsp")
                ? MediaType.Stream
                : MediaFileExtensions.ClassifyExtension(location);

            items.Add(new MediaItem(
                Guid.NewGuid(),
                location,
                string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(location) : title,
                type,
                duration));
        }

        return items;
    }

    public static string Serialize(IEnumerable<MediaItem> items, string playlistTitle = "Frog Player Playlist")
    {
        ArgumentNullException.ThrowIfNull(items);
        var trackList = new XElement(XspfNs + "trackList",
            items.Select(item =>
            {
                var el = new XElement(XspfNs + "track",
                    new XElement(XspfNs + "location", item.SourceUri),
                    new XElement(XspfNs + "title", item.DisplayName));
                if (item.Duration > TimeSpan.Zero)
                {
                    el.Add(new XElement(XspfNs + "duration", (long)item.Duration.TotalMilliseconds));
                }

                return el;
            }));

        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", "yes"),
            new XElement(XspfNs + "playlist",
                new XAttribute("version", "1"),
                new XElement(XspfNs + "title", playlistTitle),
                trackList));

        return doc.ToString();
    }
}
