using FrogPlayer.Domain.Playback;

namespace FrogPlayer.AudioEngine;

public enum AudioChannelMode
{
    Stereo = 1,
    ReverseStereo = 2,
    Left = 3,
    Right = 4,
    Dolby = 5,
}

public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault, int MaxChannels);

public interface IAudioPipeline
{
    EqualizerPreset ActivePreset { get; }
    void ApplyEqualizerPreset(EqualizerPreset preset);
    double ComputeNormalizationGain(double? trackGainDb, double targetLufs = -18.0);
}

public sealed class ParametricEqualizer : IAudioPipeline
{
    public static readonly double[] IsoBandFrequenciesHz =
        [31.25, 62.5, 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 16000.0];

    public static readonly double[] VlcBandFrequenciesHz =
        [60.0, 170.0, 310.0, 600.0, 1000.0, 3000.0, 6000.0, 12000.0, 14000.0, 16000.0];

    public static IReadOnlyDictionary<string, EqualizerPreset> BuiltInPresets { get; } =
        new Dictionary<string, EqualizerPreset>(StringComparer.OrdinalIgnoreCase)
        {
            // Core & Frog Player custom presets
            ["Flat"] = new("Flat", 0, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
            ["Bass Boost"] = new("Bass Boost", -3.0, [6, 5, 4, 2, 0, 0, 0, 0, 1, 2]),
            ["Vocal Clarity"] = new("Vocal Clarity", -1.5, [-2, -2, -1, 1, 3, 4, 4, 3, 1, 0]),
            ["Cinema"] = new("Cinema", -2.5, [4, 3, 2, 0, -1, 0, 2, 3, 3, 2]),
            ["Podcast"] = new("Podcast", -1.0, [-4, -3, -1, 1, 3, 4, 3, 2, 0, -1]),
            ["Electronic"] = new("Electronic", -2.0, [5, 4, 1, 0, -2, 1, 2, 3, 4, 5]),
            ["Acoustic"] = new("Acoustic", -1.5, [2, 2, 1, 0, 1, 1, 2, 3, 2, 1]),
            ["Late Night"] = new("Late Night", -2.0, [-3, -2, 0, 2, 3, 3, 2, 1, -1, -2]),

            // Official VLC 10-band equalizer presets (from vlc/modules/audio_filter/equalizer_presets.h, clamped to [-12, 12] dB)
            ["Classical"] = new("Classical", 0, [0, 0, 0, 0, 0, 0, -7.2, -7.2, -7.2, -9.6]),
            ["Club"] = new("Club", -4.0, [0, 0, 8.0, 5.6, 5.6, 5.6, 3.2, 0, 0, 0]),
            ["Dance"] = new("Dance", -4.0, [9.6, 7.2, 2.4, 0, 0, -5.6, -7.2, -7.2, 0, 0]),
            ["Full Bass"] = new("Full Bass", -4.0, [-8.0, 9.6, 9.6, 5.6, 1.6, -4.0, -8.0, -10.4, -11.2, -11.2]),
            ["Full Bass & Treble"] = new("Full Bass & Treble", -6.0, [7.2, 5.6, 0, -7.2, -4.8, 1.6, 8.0, 11.2, 12.0, 12.0]),
            ["Full Treble"] = new("Full Treble", -6.0, [-9.6, -9.6, -9.6, -4.0, 2.4, 11.2, 12.0, 12.0, 12.0, 12.0]),
            ["Headphones"] = new("Headphones", -6.0, [4.8, 11.2, 5.6, -3.2, -2.4, 1.6, 4.8, 9.6, 12.0, 12.0]),
            ["Large Hall"] = new("Large Hall", -5.0, [10.4, 10.4, 5.6, 5.6, 0, -4.8, -4.8, -4.8, 0, 0]),
            ["Live"] = new("Live", -3.0, [-4.8, 0, 4.0, 5.6, 5.6, 5.6, 4.0, 2.4, 2.4, 2.4]),
            ["Party"] = new("Party", -4.0, [7.2, 7.2, 0, 0, 0, 0, 0, 0, 7.2, 7.2]),
            ["Pop"] = new("Pop", -4.0, [-1.6, 4.8, 7.2, 8.0, 5.6, 0, -2.4, -2.4, -1.6, -1.6]),
            ["Reggae"] = new("Reggae", -3.0, [0, 0, 0, -5.6, 0, 6.4, 6.4, 0, 0, 0]),
            ["Rock"] = new("Rock", -5.5, [8.0, 4.8, -5.6, -8.0, -3.2, 4.0, 8.8, 11.2, 11.2, 11.2]),
            ["Ska"] = new("Ska", -5.5, [-2.4, -4.8, -4.0, 0, 4.0, 5.6, 8.8, 9.6, 11.2, 9.6]),
            ["Soft"] = new("Soft", -6.0, [4.8, 1.6, 0, -2.4, 0, 4.0, 8.0, 9.6, 11.2, 12.0]),
            ["Soft Rock"] = new("Soft Rock", -4.5, [4.0, 4.0, 2.4, 0, -4.0, -5.6, -3.2, 0, 2.4, 8.8]),
            ["Techno"] = new("Techno", -5.0, [8.0, 5.6, 0, -5.6, -4.8, 0, 8.0, 9.6, 9.6, 8.8]),
        };

    public EqualizerPreset ActivePreset { get; private set; } = BuiltInPresets["Flat"];

    public void ApplyEqualizerPreset(EqualizerPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (preset.BandGainsDb.Count != IsoBandFrequenciesHz.Length)
        {
            throw new ArgumentException($"Equalizer requires exactly {IsoBandFrequenciesHz.Length} bands.", nameof(preset));
        }

        var clampedBands = preset.BandGainsDb.Select(g => Math.Clamp(g, -12.0, 12.0)).ToArray();
        var maxPositiveBoost = clampedBands.Max();
        var requestedPreAmp = Math.Clamp(preset.PreAmpDb, -12.0, 12.0);
        // Prevent digital clipping when total positive boost exceeds 0 dBFS headroom.
        var safePreAmp = maxPositiveBoost + requestedPreAmp > 0
            ? Math.Max(-12.0, -maxPositiveBoost)
            : requestedPreAmp;

        ActivePreset = preset with { PreAmpDb = safePreAmp, BandGainsDb = clampedBands };
    }

    public double ComputeNormalizationGain(double? trackGainDb, double targetLufs = -18.0)
    {
        if (trackGainDb is null || double.IsNaN(trackGainDb.Value) || double.IsInfinity(trackGainDb.Value))
        {
            return 1.0;
        }

        // Standard ReplayGain reference is -18 LUFS.
        var deltaDb = trackGainDb.Value + (targetLufs - (-18.0));
        var linear = Math.Pow(10.0, Math.Clamp(deltaDb, -24.0, 12.0) / 20.0);
        return Math.Clamp(linear, 0.05, 2.0);
    }
}
