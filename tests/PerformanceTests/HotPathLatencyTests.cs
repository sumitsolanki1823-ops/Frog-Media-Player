using System.Diagnostics;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Subtitles;
using Xunit;

namespace FrogPlayer.PerformanceTests;

public sealed class HotPathLatencyTests
{
    [Fact]
    public void SubtitleBinarySearch_10000Cues_CompletesWithinBudget()
    {
        var cues = Enumerable.Range(0, 10_000)
            .Select(i => new SubtitleCue(i + 1, TimeSpan.FromSeconds(i * 2), TimeSpan.FromSeconds((i * 2) + 1.5), $"Cue {i}"))
            .ToArray();

        var index = new SubtitleCueIndex(cues);
        Span<SubtitleCue> buffer = new SubtitleCue[4];

        // Warmup
        _ = index.GetActiveCues(TimeSpan.FromSeconds(5000), TimeSpan.Zero, buffer);

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10_000; i++)
        {
            _ = index.GetActiveCues(TimeSpan.FromSeconds((i * 2) + 0.5), TimeSpan.Zero, buffer);
        }

        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 100, $"10k cue lookups took {sw.ElapsedMilliseconds} ms.");
    }
}
