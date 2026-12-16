using System.Text.Json;

namespace FrogPlayer.Input;

public sealed record KeybindingLoadResult(Keymap Keymap, IReadOnlyList<string> Warnings, bool UsedDefaults);

public interface IKeybindingService
{
    string FilePath { get; }
    KeybindingLoadResult Current { get; }
    KeybindingLoadResult Reload();
    void EnsureStarterFile();
}

public sealed class JsonKeybindingService : IKeybindingService, IDisposable
{
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private KeybindingLoadResult _current;

    public JsonKeybindingService(string? keybindingsPath = null)
    {
        var appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrogPlayer");
        FilePath = Path.GetFullPath(keybindingsPath ?? Path.Combine(appDataRoot, "keybindings.json"));
        Directory.CreateDirectory(appDataRoot);
        EnsureStarterFile();
        _current = Load();
    }

    public string FilePath { get; }

    public KeybindingLoadResult Current => _current;

    public KeybindingLoadResult Reload()
    {
        _reloadLock.Wait();
        try
        {
            _current = Load();
            return _current;
        }
        finally
        {
            _reloadLock.Release();
        }
    }

    public void EnsureStarterFile()
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(FilePath)) return;

        var starter = new KeymapDocument
        {
            ExtendsDefaults = true,
            Gestures = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase),
        };

        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, JsonKeymapDocumentSerializer.Serialize(starter));
        File.Move(tempPath, FilePath, overwrite: false);
    }

    private KeybindingLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            EnsureStarterFile();
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var document = JsonKeymapDocumentSerializer.Deserialize(json);
            if (document is null)
            {
                return new KeybindingLoadResult(Keymap.Create(new KeymapDocument()),
                    ["Keybindings file is malformed; built-in defaults were loaded."], true);
            }

            var warnings = new List<string>();
            var normalized = new KeymapDocument
            {
                ExtendsDefaults = document.ExtendsDefaults,
                Gestures = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase),
            };

            foreach (var (rawCommandId, rawGestures) in document.Gestures)
            {
                if (string.IsNullOrWhiteSpace(rawCommandId)) continue;

                var validGestures = new List<string>();
                foreach (var rawGesture in rawGestures ?? Array.Empty<string>())
                {
                    if (KeyGestureParser.TryParse(rawGesture, out _)) validGestures.Add(rawGesture);
                    else warnings.Add($"Ignored invalid gesture '{rawGesture}' for '{rawCommandId}'.");
                }

                if (validGestures.Count == 0)
                {
                    normalized.Gestures[rawCommandId] = Array.Empty<string>();
                    continue;
                }

                normalized.Gestures[rawCommandId] = validGestures;
            }

            warnings.AddRange(FindCollisions(normalized));
            return new KeybindingLoadResult(Keymap.Create(normalized), warnings, false);
        }
        catch (IOException ex)
        {
            return new KeybindingLoadResult(Keymap.Create(new KeymapDocument()),
                [$"Could not read keybindings file; built-in defaults were loaded. ({ex.Message})"], true);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new KeybindingLoadResult(Keymap.Create(new KeymapDocument()),
                [$"Keybindings file is not accessible; built-in defaults were loaded. ({ex.Message})"], true);
        }
        catch (JsonException ex)
        {
            return new KeybindingLoadResult(Keymap.Create(new KeymapDocument()),
                [$"Keybindings file is malformed; built-in defaults were loaded. ({ex.Message})"], true);
        }
    }

    private static List<string> FindCollisions(KeymapDocument document)
    {
        var warnings = new List<string>();
        var gestureOwners = new Dictionary<KeyGestureSpec, string>();

        foreach (var (commandId, gestures) in document.Gestures)
        {
            foreach (var gesture in gestures)
            {
                if (!KeyGestureParser.TryParse(gesture, out var spec)) continue;
                if (gestureOwners.TryGetValue(spec, out var owner))
                {
                    warnings.Add($"Gesture '{spec}' is assigned to '{commandId}' and '{owner}'; the later command takes precedence.");
                }
                else
                {
                    gestureOwners.Add(spec, commandId);
                }
            }
        }

        if (document.ExtendsDefaults)
        {
            foreach (var (commandId, gestures) in document.Gestures)
            {
                foreach (var gesture in gestures)
                {
                    if (!KeyGestureParser.TryParse(gesture, out var spec)) continue;
                    foreach (var (defaultCommandId, defaultGestures) in PlayerCommandCatalog.DefaultGestures)
                    {
                        if (defaultCommandId.Equals(commandId, StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (var defaultGesture in defaultGestures)
                        {
                            if (KeyGestureParser.TryParse(defaultGesture, out var defaultSpec) && defaultSpec == spec)
                            {
                                warnings.Add($"Custom gesture '{spec}' overrides built-in command '{defaultCommandId}' for '{commandId}'.");
                            }
                        }
                    }
                }
            }
        }

        return warnings;
    }

    public void Dispose() => _reloadLock.Dispose();
}
