using System.Text.Json;
using FrogPlayer.Domain.Playback;

namespace FrogPlayer.Settings;

public interface ISettingsStore
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}

public sealed class JsonSettingsStore : ISettingsStore, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _settingsFilePath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public JsonSettingsStore(string settingsFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
        _settingsFilePath = Path.GetFullPath(settingsFilePath);
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new AppSettings();
            }

            await using var stream = File.OpenRead(_settingsFilePath);
            var loaded = await JsonSerializer.DeserializeAsync<AppSettings>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false);

            return loaded is null ? new AppSettings() : Normalize(loaded);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = Normalize(settings);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = _settingsFilePath + ".tmp";
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, normalized, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, _settingsFilePath, overwrite: true);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private static AppSettings Normalize(AppSettings s) => s with
    {
        Volume = Math.Clamp(s.Volume, AudioLevels.MinVolume, AudioLevels.MaxVolume),
        DefaultPlaybackSpeed = Math.Clamp(s.DefaultPlaybackSpeed, 0.25, 4.0),
        LoudnessTargetLufs = Math.Clamp(s.LoudnessTargetLufs, -36.0, -5.0),
        SubtitleFontSize = Math.Clamp(s.SubtitleFontSize <= 0 ? 22.0 : s.SubtitleFontSize, 12.0, 48.0),
        MouseHideTimeoutMs = Math.Clamp(s.MouseHideTimeoutMs <= 0 ? 2200 : s.MouseHideTimeoutMs, 500, 15000),
        FileCachingMs = Math.Clamp(s.FileCachingMs <= 0 ? 300 : s.FileCachingMs, 100, 10000),
        NetworkCachingMs = Math.Clamp(s.NetworkCachingMs <= 0 ? 1000 : s.NetworkCachingMs, 100, 10000),
    };

    public void Dispose() => _ioLock.Dispose();
}
