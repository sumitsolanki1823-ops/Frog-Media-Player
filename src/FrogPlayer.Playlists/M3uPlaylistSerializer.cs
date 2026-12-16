using System.Globalization;
using System.Text;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;

namespace FrogPlayer.Playlists;

public static class M3uPlaylistSerializer
{
    public static IReadOnlyList<MediaItem> Parse(string content, string? baseDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<MediaItem>();
        }

        var items = new List<MediaItem>();
        string? pendingTitle = null;
        TimeSpan pendingDuration = TimeSpan.Zero;

        foreach (var rawLine in content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
            {
                continue;
            }

            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                var info = line["#EXTINF:".Length..];
                var commaIndex = info.IndexOf(',', StringComparison.Ordinal);
                if (commaIndex >= 0)
                {
                    if (double.TryParse(info[..commaIndex].Trim(), CultureInfo.InvariantCulture, out var sec) && sec > 0)
                    {
                        pendingDuration = TimeSpan.FromSeconds(sec);
                    }

                    pendingTitle = info[(commaIndex + 1)..].Trim();
                }

                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            if (IsUnsafeExternalScheme(line))
            {
                pendingTitle = null;
                pendingDuration = TimeSpan.Zero;
                continue;
            }

            var resolved = ResolveLocation(line, baseDirectory);
            var mediaType = Uri.TryCreate(resolved, UriKind.Absolute, out var uri) &&
                            (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                             uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                             uri.Scheme.Equals("rtsp", StringComparison.OrdinalIgnoreCase))
                ? MediaType.Stream
                : MediaFileExtensions.ClassifyExtension(resolved);

            var displayName = string.IsNullOrWhiteSpace(pendingTitle)
                ? Path.GetFileNameWithoutExtension(resolved)
                : pendingTitle;

            items.Add(new MediaItem(Guid.NewGuid(), resolved, displayName, mediaType, pendingDuration));
            pendingTitle = null;
            pendingDuration = TimeSpan.Zero;
        }

        return items;
    }

    public static string Serialize(IEnumerable<MediaItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var sb = new StringBuilder();
        sb.AppendLine("#EXTM3U");

        foreach (var item in items)
        {
            var seconds = item.Duration > TimeSpan.Zero ? (int)Math.Round(item.Duration.TotalSeconds) : -1;
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"#EXTINF:{seconds},{item.DisplayName}"));
            sb.AppendLine(item.SourceUri);
        }

        return sb.ToString();
    }

    private static bool IsUnsafeExternalScheme(string line) =>
        line.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith(@"\\", StringComparison.Ordinal);

    private static string ResolveLocation(string line, string? baseDirectory)
    {
        if (Uri.TryCreate(line, UriKind.Absolute, out _))
        {
            return line;
        }

        return !string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.GetFullPath(Path.Combine(baseDirectory, line))
            : line;
    }
}

public sealed class PlaybackQueueManager
{
    private readonly List<MediaItem> _items = [];
    private readonly List<int> _playOrder = [];
    private int _orderCursor = -1;

    public IReadOnlyList<MediaItem> Items => _items;
    public RepeatMode RepeatMode { get; set; } = RepeatMode.None;
    public bool IsShuffleEnabled { get; private set; }
    public MediaItem? Current => _orderCursor >= 0 && _orderCursor < _playOrder.Count
        ? _items[_playOrder[_orderCursor]]
        : null;

    public void Load(IEnumerable<MediaItem> items, bool shuffle = false, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items.Clear();
        _items.AddRange(items);
        IsShuffleEnabled = shuffle;
        RebuildOrder(currentItemIndex: _items.Count > 0 ? 0 : -1, rng);
    }

    public void SetShuffle(bool enabled, Random? rng = null)
    {
        if (IsShuffleEnabled == enabled)
        {
            return;
        }

        var currentIndex = _orderCursor >= 0 && _orderCursor < _playOrder.Count ? _playOrder[_orderCursor] : -1;
        IsShuffleEnabled = enabled;
        RebuildOrder(currentIndex, rng);
    }

    public bool SelectItem(MediaItem? item)
    {
        if (item is null)
        {
            return false;
        }

        var idx = _items.FindIndex(x => x.Id == item.Id || string.Equals(x.SourceUri, item.SourceUri, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            return false;
        }

        var orderPos = _playOrder.IndexOf(idx);
        if (orderPos >= 0)
        {
            _orderCursor = orderPos;
            return true;
        }

        return false;
    }

    public MediaItem? MoveNext()
    {
        if (_playOrder.Count == 0)
        {
            return null;
        }

        if (RepeatMode == RepeatMode.RepeatOne && _orderCursor >= 0)
        {
            return Current;
        }

        if (_orderCursor + 1 < _playOrder.Count)
        {
            _orderCursor++;
            return Current;
        }

        if (RepeatMode == RepeatMode.RepeatAll)
        {
            _orderCursor = 0;
            return Current;
        }

        return null;
    }

    public MediaItem? MovePrevious()
    {
        if (_playOrder.Count == 0)
        {
            return null;
        }

        if (_orderCursor > 0)
        {
            _orderCursor--;
            return Current;
        }

        if (RepeatMode == RepeatMode.RepeatAll)
        {
            _orderCursor = _playOrder.Count - 1;
            return Current;
        }

        return Current;
    }

    private void RebuildOrder(int currentItemIndex, Random? rng)
    {
        _playOrder.Clear();
        if (_items.Count == 0)
        {
            _orderCursor = -1;
            return;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            _playOrder.Add(i);
        }

        if (IsShuffleEnabled)
        {
            var random = rng ?? Random.Shared;
            for (int i = _playOrder.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (_playOrder[i], _playOrder[j]) = (_playOrder[j], _playOrder[i]);
            }

            if (currentItemIndex >= 0)
            {
                var pos = _playOrder.IndexOf(currentItemIndex);
                if (pos > 0)
                {
                    (_playOrder[0], _playOrder[pos]) = (_playOrder[pos], _playOrder[0]);
                }

                _orderCursor = 0;
                return;
            }
        }

        _orderCursor = currentItemIndex >= 0 ? currentItemIndex : 0;
    }
}
