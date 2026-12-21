using System.Globalization;
using System.IO;
using System.Windows;
using FrogPlayer.App.DependencyInjection;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.UI.Converters;
using FrogPlayer.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FrogPlayer.UIAutomationTests;

public sealed class TransportViewModelTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "FrogPlayerUiTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task TransportViewModel_UpdatesCommandsAndTitleOnPlaybackStateChanges()
    {
        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var vm = services.GetRequiredService<MainPlayerViewModel>();
        var engine = services.GetRequiredService<IMediaPlaybackEngine>();

        Assert.False(vm.Transport.PlayPauseCommand.CanExecute(null));
        Assert.False(vm.Transport.StopCommand.CanExecute(null));

        await engine.OpenAsync(MediaItem.FromPath(@"C:\Media\nature.mp4", MediaType.Video, TimeSpan.FromSeconds(95)));

        Assert.Equal(PlaybackState.Playing, vm.Transport.PlaybackState);
        Assert.Equal("nature", vm.Transport.Title);
        Assert.Equal("01:35", vm.Transport.FormattedDuration);
        Assert.True(vm.Transport.PlayPauseCommand.CanExecute(null));
        Assert.True(vm.Transport.StopCommand.CanExecute(null));

        await vm.Transport.PlayPauseCommand.ExecuteAsync(null);
        Assert.Equal(PlaybackState.Paused, vm.Transport.PlaybackState);

        await vm.Transport.SeekDeltaCommand.ExecuteAsync(15);
        Assert.Equal("00:15", vm.Transport.FormattedPosition);
    }

    [Fact]
    public async Task MainPlayerViewModel_DropMediaAndSrt_PlaysAndRendersLiveSubtitles()
    {
        Directory.CreateDirectory(_tempDir);
        var videoPath = Path.Combine(_tempDir, "demo.mp4");
        var srtPath = Path.Combine(_tempDir, "demo.srt");
        await File.WriteAllBytesAsync(videoPath, [0x00, 0x01]);
        await File.WriteAllTextAsync(srtPath, "1\n00:00:01,000 --> 00:00:04,000\nWelcome to Frog Player!\n");

        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var vm = services.GetRequiredService<MainPlayerViewModel>();
        var coordinator = (PlaybackCoordinator)services.GetRequiredService<IMediaPlaybackEngine>();

        await vm.HandleDroppedPathsAsync([videoPath, srtPath]);

        Assert.Single(vm.Playlist.Queue);
        Assert.Equal(PlaybackState.Playing, vm.Transport.PlaybackState);
        Assert.Equal("demo.srt", vm.Subtitles.LoadedSubtitleName);

        coordinator.AdvancePosition(TimeSpan.FromSeconds(2));
        Assert.Equal("Welcome to Frog Player!", vm.Subtitles.ActiveSubtitleText);

        vm.Subtitles.NudgeDelayCommand.Execute(5000.0);
        Assert.Equal("+5000 ms", vm.Subtitles.FormattedDelay);
        Assert.Equal(string.Empty, vm.Subtitles.ActiveSubtitleText);

        vm.Subtitles.ResetDelayCommand.Execute(null);
        Assert.Equal("Welcome to Frog Player!", vm.Subtitles.ActiveSubtitleText);
    }

    [Fact]
    public void PlaybackStateConverters_HideNativeVideoHostWhenStoppedOrError()
    {
        var idle = new PlaybackStateIdleToVisibilityConverter();
        var active = new PlaybackStateActiveToVisibilityConverter();

        Assert.Equal(Visibility.Visible, idle.Convert(PlaybackState.Stopped, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Visible, idle.Convert(PlaybackState.Error, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Collapsed, idle.Convert(PlaybackState.Playing, typeof(Visibility), null, CultureInfo.InvariantCulture));

        Assert.Equal(Visibility.Collapsed, active.Convert(PlaybackState.Stopped, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Collapsed, active.Convert(PlaybackState.Error, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Collapsed, active.Convert(null, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Visible, active.Convert(PlaybackState.Opening, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Visible, active.Convert(PlaybackState.Playing, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Visible, active.Convert(PlaybackState.Paused, typeof(Visibility), null, CultureInfo.InvariantCulture));
        Assert.Equal(Visibility.Visible, active.Convert(PlaybackState.Buffering, typeof(Visibility), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task MultiFileQueue_SkipsEmptyFilesExpandsFoldersAndAdvancesPastError()
    {
        Directory.CreateDirectory(_tempDir);
        var folder = Path.Combine(_tempDir, "nested");
        Directory.CreateDirectory(folder);
        var emptyFile = Path.Combine(_tempDir, "broken.mp4");
        var validA = Path.Combine(_tempDir, "a.mp4");
        var validB = Path.Combine(folder, "b.mp4");
        await File.WriteAllBytesAsync(emptyFile, []);
        await File.WriteAllBytesAsync(validA, [0x01, 0x02]);
        await File.WriteAllBytesAsync(validB, [0x03, 0x04]);

        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var vm = services.GetRequiredService<MainPlayerViewModel>();
        var bus = services.GetRequiredService<FrogPlayer.Core.Events.IMediaEventBus>();

        await vm.HandleDroppedPathsAsync([emptyFile, validA, folder]);

        Assert.Equal(2, vm.Playlist.Queue.Count);
        Assert.True(vm.Playlist.HasMultipleItems);
        Assert.Equal("a", vm.Playlist.CurrentItem?.DisplayName);

        bus.Publish(new PlaybackErrorEvent("Test playback error"));
        Assert.True(vm.Transport.IsStatusError);
        Assert.Equal("Test playback error", vm.Transport.StatusBanner);

        bus.Publish(new PlaybackStateChangedEvent(PlaybackState.Playing, PlaybackState.Error, vm.Playlist.CurrentItem));
        Assert.Equal("b", vm.Playlist.CurrentItem?.DisplayName);

        vm.Transport.DismissStatusCommand.Execute(null);
        Assert.Null(vm.Transport.StatusBanner);
        Assert.False(vm.Transport.IsStatusError);
    }

    [Fact]
    public async Task PlaylistViewModel_SearchReorderSortAndSummaryWorkCorrectly()
    {
        Directory.CreateDirectory(_tempDir);
        var charlie = Path.Combine(_tempDir, "charlie.mp4");
        var alpha = Path.Combine(_tempDir, "alpha.mp4");
        var bravo = Path.Combine(_tempDir, "bravo.mp4");
        await File.WriteAllBytesAsync(charlie, [0x01]);
        await File.WriteAllBytesAsync(alpha, [0x02]);
        await File.WriteAllBytesAsync(bravo, [0x03]);

        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var vm = services.GetRequiredService<MainPlayerViewModel>();
        await vm.Playlist.AddPathsAsync([charlie, alpha, bravo], autoPlayFirst: true);

        Assert.Equal("3 items", vm.Playlist.QueueSummaryText);
        Assert.False(vm.Playlist.IsQueueEmpty);
        Assert.Equal(3, vm.Playlist.FilteredQueue.Count);

        vm.Playlist.SearchQuery = "alp";
        Assert.Single(vm.Playlist.FilteredQueue);
        Assert.Equal("alpha", vm.Playlist.FilteredQueue[0].DisplayName);

        vm.Playlist.ClearSearchCommand.Execute(null);
        Assert.Equal(3, vm.Playlist.FilteredQueue.Count);

        vm.Playlist.MoveItemDownCommand.Execute(vm.Playlist.Queue[0]);
        Assert.Equal("charlie", vm.Playlist.Queue[1].DisplayName);

        vm.Playlist.MoveItemUpCommand.Execute(vm.Playlist.Queue[2]);
        Assert.Equal("bravo", vm.Playlist.Queue[1].DisplayName);

        vm.Playlist.SortByNameCommand.Execute(null);
        Assert.Equal(["alpha", "bravo", "charlie"], vm.Playlist.Queue.Select(static x => x.DisplayName).ToArray());
    }

    [Fact]
    public async Task MainPlayerViewModel_SleepTimerAndMiniModeOperateCleanly()
    {
        var services = new ServiceCollection()
            .AddFrogPlayerServices(Path.Combine(_tempDir, "settings.json"), Path.Combine(_tempDir, "library.db"), useNativeLibVlc: false)
            .BuildServiceProvider();

        using var vm = services.GetRequiredService<MainPlayerViewModel>();
        var engine = services.GetRequiredService<IMediaPlaybackEngine>();
        var bus = services.GetRequiredService<FrogPlayer.Core.Events.IMediaEventBus>();
        var item = MediaItem.FromPath(@"C:\Media\movie.mp4", MediaType.Video, TimeSpan.FromMinutes(2));

        Assert.False(vm.IsMiniMode);
        vm.ToggleMiniModeCommand.Execute(null);
        Assert.True(vm.IsMiniMode);
        vm.ToggleMiniModeCommand.Execute(null);
        Assert.False(vm.IsMiniMode);

        vm.StartSleepTimer(TimeSpan.FromMinutes(15));
        Assert.True(vm.IsSleepTimerActive);
        Assert.False(vm.IsSleepOnTrackEnd);
        Assert.StartsWith("Sleep ", vm.SleepTimerLabel, StringComparison.Ordinal);

        vm.CancelSleepTimerCommand.Execute(null);
        Assert.False(vm.IsSleepTimerActive);
        Assert.Equal(string.Empty, vm.SleepTimerLabel);

        await engine.OpenAsync(item);
        vm.SetSleepTimerAction(SleepTimerAction.Pause);
        vm.StartSleepAfterCurrentTrack();
        Assert.True(vm.IsSleepTimerActive);
        Assert.True(vm.IsSleepOnTrackEnd);

        bus.Publish(new PlaybackStateChangedEvent(PlaybackState.Playing, PlaybackState.Completed, item));
        await Task.Delay(50);

        Assert.False(vm.IsSleepTimerActive);
        Assert.False(vm.IsSleepOnTrackEnd);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
