namespace FrogPlayer.MediaEngine;

/// <summary>
/// Maps high-level LAV / K-Lite style decoder and audio output profiles to LibVLC media options.
/// </summary>
public static class LibVlcDecoderOptionMapper
{
    public static IReadOnlyList<string> BuildDecoderOptions(bool useHardwareDecoding, string? hardwareDecoderProfile)
    {
        if (!useHardwareDecoding)
        {
            return [":avcodec-hw=none"];
        }

        return hardwareDecoderProfile switch
        {
            "DXVA2 (Legacy GPU)" => [":avcodec-hw=dxva2"],
            "Direct3D11 Zero-Copy" => [":avcodec-hw=d3d11va", ":avcodec-fast"],
            "Software (FFmpeg CPU)" => [":avcodec-hw=none"],
            _ => [":avcodec-hw=d3d11va"],
        };
    }

    public static string? ResolveAudioOutputOption(string? audioOutputEngine) =>
        audioOutputEngine switch
        {
            "MMDevice (WASAPI)" => ":aout=mmdevice",
            "DirectSound" => ":aout=directsound",
            "WaveOut" => ":aout=waveout",
            _ => null,
        };

    public const string DefaultCinemaAudioMode = "Auto (PCM Decode)";
    public const string CinemaDialogueBoostMode = "Cinema Dialogue Boost (IMAX / 4K)";
    public const string PassthroughStandardMode = "HDMI / SPDIF Passthrough (AC-3 / DTS)";
    public const string PassthroughHdMode = "HDMI HD Passthrough (TrueHD / DTS-HD)";

    public const int DefaultLocalFileCachingMs = 1000;
    public const int LargeMovieFileCachingMs = 1500;
    public const long LargeMovieThresholdBytes = 1024L * 1024L * 1024L; // 1 GiB

    /// <summary>
    /// Maps Frog Player cinema/IMAX audio profiles to native VLC mmdevice/downmix/resampler flags
    /// (matching vlc/modules/audio_output/mmdevice.c and vlc/src/libvlc-module.c).
    /// </summary>
    public static IReadOnlyList<string> BuildCinemaAudioOptions(string? cinemaAudioMode, out bool forceDialogueBoostFilters)
    {
        forceDialogueBoostFilters = false;
        switch (cinemaAudioMode)
        {
            case CinemaDialogueBoostMode:
                forceDialogueBoostFilters = true;
                return
                [
                    ":mmdevice-passthrough=0",
                    ":force-dolby-surround=1",
                    ":audio-resampler=soxr",
                    ":audio-time-stretch",
                    ":avcodec-threads=0",
                ];

            case PassthroughStandardMode:
                return
                [
                    ":mmdevice-passthrough=1",
                    ":audio-time-stretch",
                    ":avcodec-threads=0",
                ];

            case PassthroughHdMode:
                return
                [
                    ":mmdevice-passthrough=2",
                    ":audio-time-stretch",
                    ":avcodec-threads=0",
                ];

            default:
                // Safe software PCM decoding handles TrueHD / Atmos / DTS-HD MA / E-AC-3 / AC-3 / FLAC 7.1
                // reliably on laptop speakers, headphones, USB DACs, and non-Atmos TVs.
                return
                [
                    ":mmdevice-passthrough=0",
                    ":force-dolby-surround=0",
                    ":audio-resampler=soxr",
                    ":audio-time-stretch",
                    ":avcodec-threads=0",
                ];
        }
    }

    /// <summary>
    /// Ensures large 4K / IMAX remux files (&gt;= 1 GiB) receive enough demux/file cache
    /// to prevent high-bitrate lossless audio underruns.
    /// </summary>
    public static int ResolveEffectiveFileCachingMs(int configuredMs, long fileSizeBytes)
    {
        var baseMs = configuredMs > 0 ? Math.Clamp(configuredMs, 100, 10000) : DefaultLocalFileCachingMs;
        if (fileSizeBytes >= LargeMovieThresholdBytes && baseMs < LargeMovieFileCachingMs)
        {
            return LargeMovieFileCachingMs;
        }

        return baseMs;
    }
}

/// <summary>
/// Translates cryptic native LibVLC demux/codec log lines into user-facing error messages.
/// </summary>
public static class LibVlcErrorFormatter
{
    public static bool IsSecondaryDemuxProbeNoise(string? module, string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return true;
        }

        if (message.Contains("cannot peek", StringComparison.OrdinalIgnoreCase) &&
            module is not null &&
            (module.Equals("mjpeg", StringComparison.OrdinalIgnoreCase) ||
             module.Equals("ps", StringComparison.OrdinalIgnoreCase) ||
             module.Equals("es", StringComparison.OrdinalIgnoreCase) ||
             module.Equals("ts", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    public static string FormatFriendlyError(string? mediaName, string? rawEngineLog)
    {
        var label = string.IsNullOrWhiteSpace(mediaName) ? "this media" : $"'{mediaName}'";
        if (string.IsNullOrWhiteSpace(rawEngineLog))
        {
            return $"Could not play {label}. Check that the file exists and uses a supported format.";
        }

        if (rawEngineLog.Contains("cannot peek", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("no moov", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("EOF", StringComparison.OrdinalIgnoreCase))
        {
            return $"Cannot open {label} — the file appears incomplete, empty, or damaged.";
        }

        if (rawEngineLog.Contains("cannot open file", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("No such file", StringComparison.OrdinalIgnoreCase))
        {
            return $"Cannot find or access {label} on disk.";
        }

        if (rawEngineLog.Contains("403", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("404", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("HTTP", StringComparison.OrdinalIgnoreCase) ||
            rawEngineLog.Contains("TLS", StringComparison.OrdinalIgnoreCase))
        {
            return $"Stream connection failed for {label} ({rawEngineLog.Trim()}).";
        }

        return $"Could not play {label}: {rawEngineLog.Trim()}";
    }
}
