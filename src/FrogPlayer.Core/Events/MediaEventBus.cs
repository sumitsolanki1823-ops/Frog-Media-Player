using System.Collections.Concurrent;
using System.Globalization;
using FrogPlayer.Domain.Media;

namespace FrogPlayer.Core.Events;

public interface IMediaEventBus
{
    IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : notnull;
    void Publish<TEvent>(TEvent message) where TEvent : notnull;
}

public sealed class InMemoryMediaEventBus : IMediaEventBus
{
    private readonly ConcurrentDictionary<Type, List<Delegate>> _handlers = new();
    private readonly object _sync = new();

    public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : notnull
    {
        ArgumentNullException.ThrowIfNull(handler);
        lock (_sync)
        {
            var list = _handlers.GetOrAdd(typeof(TEvent), static _ => new List<Delegate>());
            list.Add(handler);
        }

        return new Subscription(() =>
        {
            lock (_sync)
            {
                if (_handlers.TryGetValue(typeof(TEvent), out var list))
                {
                    list.Remove(handler);
                }
            }
        });
    }

    public void Publish<TEvent>(TEvent message) where TEvent : notnull
    {
        ArgumentNullException.ThrowIfNull(message);
        Delegate[] snapshot;
        lock (_sync)
        {
            if (!_handlers.TryGetValue(typeof(TEvent), out var list) || list.Count == 0)
            {
                return;
            }

            snapshot = list.ToArray();
        }

        foreach (var del in snapshot)
        {
            ((Action<TEvent>)del)(message);
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                unsubscribe();
            }
        }
    }
}

public static class TimecodeFormatter
{
    public static string Format(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        return duration.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{duration.Minutes:00}:{duration.Seconds:00}");
    }
}

public static class MediaFileExtensions
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".avi", ".mov", ".m4v", ".ts", ".m2ts", ".mts", ".wmv", ".flv", ".mpg", ".mpeg", ".vob", ".3gp", ".ogv", ".asf", ".divx"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".aac", ".ogg", ".opus", ".m4a", ".m4b", ".alac", ".wma", ".aiff", ".aif", ".mka"
    };

    public static MediaType ClassifyExtension(string pathOrExtension)
    {
        if (string.IsNullOrWhiteSpace(pathOrExtension))
        {
            return MediaType.Unknown;
        }

        var ext = pathOrExtension.StartsWith('.') ? pathOrExtension : Path.GetExtension(pathOrExtension);
        if (VideoExtensions.Contains(ext))
        {
            return MediaType.Video;
        }

        return AudioExtensions.Contains(ext) ? MediaType.Audio : MediaType.Unknown;
    }
}
