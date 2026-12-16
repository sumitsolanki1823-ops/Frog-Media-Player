using System.IO;
using FrogPlayer.App.DependencyInjection;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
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

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
