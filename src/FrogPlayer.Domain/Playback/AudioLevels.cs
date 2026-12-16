namespace FrogPlayer.Domain.Playback;

/// <summary>
/// Shared audio-level limits so every layer (engine, settings, view models)
/// clamps to the same range instead of duplicating magic numbers.
/// </summary>
public static class AudioLevels
{
    public const double MinVolume = 0.0;

    /// <summary>VLC-style 200% software boost ceiling.</summary>
    public const double MaxVolume = 2.0;
}
