using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Events;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.Playlists;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class PlaylistViewModel : ObservableObject, IDisposable
{
    private readonly IMediaPlaybackEngine _engine;
    private readonly PlaybackQueueManager _queueManager;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDisposable _stateSub;

    [ObservableProperty]
    private MediaItem? _currentItem;

    [ObservableProperty]
    private bool _isShuffleEnabled;

    [ObservableProperty]
    private RepeatMode _repeatMode = RepeatMode.None;

    [ObservableProperty]
    private bool _isDrawerOpen;

    public ObservableCollection<MediaItem> Queue { get; } = [];

    public PlaylistViewModel(
        IMediaPlaybackEngine engine,
        PlaybackQueueManager queueManager,
        IMediaEventBus eventBus,
        IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(queueManager);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _engine = engine;
        _queueManager = queueManager;
        _dispatcher = dispatcher;
        _stateSub = eventBus.Subscribe<PlaybackStateChangedEvent>(OnPlaybackStateChanged);
    }

    public async Task AddPathsAsync(IEnumerable<string> paths, bool autoPlayFirst = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var added = new List<MediaItem>();

        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath))
            {
                continue;
            }

            var ext = Path.GetExtension(rawPath);
            if (ext.Equals(".m3u", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".m3u8", StringComparison.OrdinalIgnoreCase))
            {
                var content = await File.ReadAllTextAsync(rawPath, cancellationToken).ConfigureAwait(false);
                var parsed = M3uPlaylistSerializer.Parse(content, Path.GetDirectoryName(rawPath));
                added.AddRange(parsed);
            }
            else if (ext.Equals(".pls", StringComparison.OrdinalIgnoreCase))
            {
                var content = await File.ReadAllTextAsync(rawPath, cancellationToken).ConfigureAwait(false);
                added.AddRange(PlsPlaylistSerializer.Parse(content, Path.GetDirectoryName(rawPath)));
            }
            else if (ext.Equals(".xspf", StringComparison.OrdinalIgnoreCase))
            {
                var content = await File.ReadAllTextAsync(rawPath, cancellationToken).ConfigureAwait(false);
                added.AddRange(XspfPlaylistSerializer.Parse(content));
            }
            else
            {
                var mediaType = MediaFileExtensions.ClassifyExtension(rawPath);
                if (mediaType != MediaType.Unknown)
                {
                    added.Add(MediaItem.FromPath(Path.GetFullPath(rawPath), mediaType));
                }
            }
        }

        if (added.Count == 0)
        {
            return;
        }

        var allItems = Queue.Concat(added).ToArray();
        _queueManager.Load(allItems, IsShuffleEnabled);

        _dispatcher.Invoke(() =>
        {
            foreach (var item in added)
            {
                Queue.Add(item);
            }
        });

        if (autoPlayFirst)
        {
            var first = added[0];
            _queueManager.SelectItem(first);
            _dispatcher.Invoke(() => CurrentItem = first);
            await _engine.OpenAsync(first, cancellationToken).ConfigureAwait(false);
        }
        else if (CurrentItem is not null)
        {
            _queueManager.SelectItem(CurrentItem);
        }
    }

    public void EnqueueExternalItem(MediaItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var allItems = Queue.Append(item).ToArray();
        _queueManager.Load(allItems, IsShuffleEnabled);
        if (CurrentItem is not null)
        {
            _queueManager.SelectItem(CurrentItem);
        }

        _dispatcher.Invoke(() => Queue.Add(item));
    }

    public async Task OpenLocationAsync(
        string uriOrPath,
        string? displayName = null,
        bool isStream = true,
        TimeSpan duration = default,
        string? audioSlaveUri = null,
        string? qualityLabel = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(uriOrPath))
        {
            return;
        }

        var title = string.IsNullOrWhiteSpace(displayName) ? uriOrPath : displayName.Trim();
        var item = new MediaItem(
            Guid.NewGuid(),
            uriOrPath.Trim(),
            title,
            isStream ? MediaType.Stream : MediaType.Video,
            duration,
            AudioSlaveUri: audioSlaveUri,
            QualityLabel: qualityLabel);
        var allItems = Queue.Append(item).ToArray();
        _queueManager.Load(allItems, IsShuffleEnabled);
        _queueManager.SelectItem(item);
        _dispatcher.Invoke(() =>
        {
            Queue.Add(item);
            CurrentItem = item;
        });

        await _engine.OpenAsync(item, cancellationToken).ConfigureAwait(false);
    }

    public async Task ReplaceCurrentStreamAsync(
        string uriOrPath,
        string displayName,
        TimeSpan duration,
        string? audioSlaveUri,
        string? qualityLabel,
        CancellationToken cancellationToken = default)
    {
        var updated = new MediaItem(
            CurrentItem?.Id ?? Guid.NewGuid(),
            uriOrPath.Trim(),
            string.IsNullOrWhiteSpace(displayName) ? uriOrPath : displayName.Trim(),
            MediaType.Stream,
            duration,
            AudioSlaveUri: audioSlaveUri,
            QualityLabel: qualityLabel);

        _dispatcher.Invoke(() =>
        {
            if (CurrentItem is not null)
            {
                var idx = Queue.IndexOf(CurrentItem);
                if (idx >= 0)
                {
                    Queue[idx] = updated;
                }
                else
                {
                    Queue.Add(updated);
                }
            }
            else
            {
                Queue.Add(updated);
            }

            CurrentItem = updated;
        });

        _queueManager.Load(Queue.ToArray(), IsShuffleEnabled);
        _queueManager.SelectItem(updated);
        await _engine.OpenAsync(updated, cancellationToken).ConfigureAwait(false);
    }

    public event EventHandler? PlaylistCompleted;

    [RelayCommand]
    private async Task PlayItemAsync(MediaItem? item, CancellationToken cancellationToken)
    {
        if (item is null)
        {
            return;
        }

        _queueManager.SelectItem(item);
        _dispatcher.Invoke(() => CurrentItem = item);
        await _engine.OpenAsync(item, cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private async Task NextAsync(CancellationToken cancellationToken)
    {
        var next = _queueManager.MoveNext();
        if (next is not null)
        {
            _dispatcher.Invoke(() => CurrentItem = next);
            await _engine.OpenAsync(next, cancellationToken).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private async Task PreviousAsync(CancellationToken cancellationToken)
    {
        var prev = _queueManager.MovePrevious();
        if (prev is not null)
        {
            _dispatcher.Invoke(() => CurrentItem = prev);
            await _engine.OpenAsync(prev, cancellationToken).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private void RemoveItem(MediaItem? item)
    {
        if (item is null)
        {
            return;
        }

        _dispatcher.Invoke(() => Queue.Remove(item));
        _queueManager.Load(Queue, IsShuffleEnabled);
    }

    [RelayCommand]
    private async Task ClearQueueAsync(CancellationToken cancellationToken)
    {
        _dispatcher.Invoke(() =>
        {
            Queue.Clear();
            CurrentItem = null;
        });
        _queueManager.Load(Array.Empty<MediaItem>(), IsShuffleEnabled);
        await _engine.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffleEnabled = !IsShuffleEnabled;
        _queueManager.SetShuffle(IsShuffleEnabled);
    }

    [RelayCommand]
    private void CycleRepeat()
    {
        RepeatMode = RepeatMode switch
        {
            RepeatMode.None => RepeatMode.RepeatAll,
            RepeatMode.RepeatAll => RepeatMode.RepeatOne,
            _ => RepeatMode.None,
        };
        _queueManager.RepeatMode = RepeatMode;
    }

    [RelayCommand]
    private void ToggleDrawer() => IsDrawerOpen = !IsDrawerOpen;

    public async Task OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        if (!Directory.Exists(folderPath))
        {
            return;
        }

        var files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.AllDirectories)
            .Where(static p => MediaFileExtensions.ClassifyExtension(p) != MediaType.Unknown)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length > 0)
        {
            await AddPathsAsync(files, autoPlayFirst: true, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task SavePlaylistAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var items = Queue.ToArray();
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var serialized = ext switch
        {
            ".pls" => PlsPlaylistSerializer.Serialize(items),
            ".xspf" => XspfPlaylistSerializer.Serialize(items),
            _ => M3uPlaylistSerializer.Serialize(items),
        };

        var fullPath = Path.GetFullPath(filePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        await File.WriteAllTextAsync(fullPath, serialized, cancellationToken).ConfigureAwait(false);
    }

    private void OnPlaybackStateChanged(PlaybackStateChangedEvent evt)
    {
        if (evt.Current == PlaybackState.Completed)
        {
            var next = _queueManager.MoveNext();
            if (next is not null)
            {
                _dispatcher.Invoke(() => CurrentItem = next);
                _ = _engine.OpenAsync(next);
            }
            else
            {
                PlaylistCompleted?.Invoke(this, EventArgs.Empty);
            }
        }
        else if (evt.Item is not null)
        {
            _dispatcher.Invoke(() => CurrentItem = evt.Item);
        }
    }

    public void Dispose() => _stateSub.Dispose();
}
