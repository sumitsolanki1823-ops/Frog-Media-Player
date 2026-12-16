using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Library;
using FrogPlayer.MediaEngine;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly IMediaLibraryStore _store;
    private readonly IMediaLibraryScanner _scanner;
    private readonly IMediaPlaybackEngine _engine;
    private readonly IUiDispatcher _dispatcher;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private SmartCollectionKind _selectedCollection = SmartCollectionKind.All;

    [ObservableProperty]
    private string _statusMessage = "Select or scan a folder to build your Frog Player library.";

    [ObservableProperty]
    private bool _isScanning;

    public ObservableCollection<LibraryEntry> Entries { get; } = [];
    public IReadOnlyList<SmartCollectionKind> Collections { get; } = Enum.GetValues<SmartCollectionKind>();

    public LibraryViewModel(
        IMediaLibraryStore store,
        IMediaLibraryScanner scanner,
        IMediaPlaybackEngine engine,
        IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _store = store;
        _scanner = scanner;
        _engine = engine;
        _dispatcher = dispatcher;
    }

    public async Task InitializeAndRefreshAsync(CancellationToken cancellationToken = default)
    {
        await _store.InitializeAsync(cancellationToken).ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ScanFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        _dispatcher.Invoke(() =>
        {
            IsScanning = true;
            StatusMessage = $"Scanning '{folderPath}'...";
        });

        try
        {
            await _store.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var existing = await _store.GetFingerprintsAsync(cancellationToken).ConfigureAwait(false);
            var diff = await _scanner.ScanFolderAsync(folderPath, existing, cancellationToken).ConfigureAwait(false);

            if (diff.AddedOrUpdated.Count > 0)
            {
                var now = DateTime.UtcNow;
                var upserts = diff.AddedOrUpdated.Select(item =>
                {
                    var fi = new FileInfo(item.SourceUri);
                    return new LibraryEntry(item, fi.Exists ? fi.Length : 0, fi.Exists ? fi.LastWriteTimeUtc : now, TimeSpan.Zero, now, null);
                });
                await _store.UpsertRangeAsync(upserts, cancellationToken).ConfigureAwait(false);
            }

            if (diff.RemovedPaths.Count > 0)
            {
                await _store.RemovePathsAsync(diff.RemovedPaths, cancellationToken).ConfigureAwait(false);
            }

            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            _dispatcher.Invoke(() => StatusMessage = $"Scan complete: {diff.AddedOrUpdated.Count} added/updated, {diff.UnchangedCount} unchanged.");
        }
        finally
        {
            _dispatcher.Invoke(() => IsScanning = false);
        }
    }

    [RelayCommand]
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var items = await _store.QueryAsync(SearchQuery, SelectedCollection, cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() =>
        {
            Entries.Clear();
            foreach (var entry in items)
            {
                Entries.Add(entry);
            }
        });
    }

    [RelayCommand]
    private async Task PlayEntryAsync(LibraryEntry? entry, CancellationToken cancellationToken)
    {
        if (entry is null)
        {
            return;
        }

        await _engine.OpenAsync(entry.Item, cancellationToken).ConfigureAwait(false);
    }

    partial void OnSearchQueryChanged(string value) => _ = RefreshAsync();
    partial void OnSelectedCollectionChanged(SmartCollectionKind value) => _ = RefreshAsync();
}
