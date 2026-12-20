using System.Text.Json;

namespace FrogPlayer.Input;

[Flags]
public enum GestureModifiers
{
    None = 0,
    Control = 1,
    Alt = 2,
    Shift = 4,
}

public readonly record struct KeyGestureSpec(string Key, GestureModifiers Modifiers)
{
    public override string ToString()
    {
        var parts = new List<string>(4);
        if (Modifiers.HasFlag(GestureModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(GestureModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(GestureModifiers.Shift)) parts.Add("Shift");

        parts.Add(Key switch
        {
            "OemOpenBrackets" => "[",
            "OemCloseBrackets" => "]",
            "OemPlus" => "=",
            _ => Key,
        });
        return string.Join("+", parts);
    }
}

public sealed class KeymapDocument
{
    public bool ExtendsDefaults { get; init; } = true;
    public Dictionary<string, IReadOnlyList<string>> Gestures { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class Keymap
{
    private readonly Dictionary<KeyGestureSpec, string> _gestureToCommand;

    private Keymap(Dictionary<KeyGestureSpec, string> gestureToCommand)
    {
        _gestureToCommand = gestureToCommand;
    }

    public static Keymap Create(KeymapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var result = new Dictionary<KeyGestureSpec, string>();

        if (document.ExtendsDefaults)
        {
            foreach (var (commandId, gestures) in PlayerCommandCatalog.DefaultGestures)
            {
                foreach (var gesture in gestures)
                {
                    if (KeyGestureParser.TryParse(gesture, out var spec))
                    {
                        result[spec] = commandId;
                    }
                }
            }
        }

        foreach (var (commandId, rawGestures) in document.Gestures)
        {
            var customGestures = rawGestures ?? Array.Empty<string>();
            if (document.ExtendsDefaults)
            {
                foreach (var (existingGesture, existingCommand) in result.ToArray())
                {
                    if (string.Equals(existingCommand, commandId, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Remove(existingGesture);
                    }
                }
            }

            foreach (var rawGesture in customGestures)
            {
                if (KeyGestureParser.TryParse(rawGesture, out var spec))
                {
                    result[spec] = commandId;
                }
            }
        }

        return new Keymap(result);
    }

    public string? Resolve(string keyName, GestureModifiers modifiers)
    {
        if (KeyGestureParser.IsValidKeyName(keyName) &&
            _gestureToCommand.TryGetValue(new KeyGestureSpec(keyName, modifiers), out var commandId))
        {
            return commandId;
        }

        return null;
    }

    public bool TryResolve(string keyName, GestureModifiers modifiers, out string? commandId) =>
        (commandId = Resolve(keyName, modifiers)) is not null;

    public IReadOnlyList<KeyGestureSpec> GetGestures(string commandId) =>
        _gestureToCommand
            .Where(pair => string.Equals(pair.Value, commandId, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Key)
            .ToArray();
}

public sealed class KeyGestureParser
{
    private static readonly HashSet<string> ValidKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "Left", "Right", "Up", "Down", "Escape", "Esc", "Space", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
        "OemOpenBrackets", "OemCloseBrackets", "OemPlus", "OemMinus", "[", "]", "+", "=",
    };

    public static bool IsValidKeyName(string keyName) =>
        !string.IsNullOrWhiteSpace(keyName) && ValidKeys.Contains(NormalizeKeyName(keyName));

    public static bool TryParse(string? text, out KeyGestureSpec spec)
    {
        spec = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        var modifiers = GestureModifiers.None;
        var keyIndex = 0;
        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= GestureModifiers.Control;
                keyIndex++;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= GestureModifiers.Alt;
                keyIndex++;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= GestureModifiers.Shift;
                keyIndex++;
            }
        }

        if (keyIndex >= parts.Length) return false;
        var keyName = NormalizeKeyName(parts[^1]);
        if (!ValidKeys.Contains(keyName)) return false;

        spec = new KeyGestureSpec(keyName, modifiers);
        return true;
    }

    private static string NormalizeKeyName(string keyName) => keyName.Trim().ToUpperInvariant() switch
    {
        "ESC" => "Escape",
        "ESCAPE" => "Escape",
        "LEFT" => "Left",
        "RIGHT" => "Right",
        "UP" => "Up",
        "DOWN" => "Down",
        "SPACE" => "Space",
        "OEMOPENBRACKETS" => "OemOpenBrackets",
        "OEMCLOSEBRACKETS" => "OemCloseBrackets",
        "OEMPLUS" => "OemPlus",
        "OEMMINUS" => "OemMinus",
        "[" => "OemOpenBrackets",
        "]" => "OemCloseBrackets",
        "+" => "OemPlus",
        "=" => "OemPlus",
        _ => keyName.Trim().ToUpperInvariant(),
    };
}

public static class JsonKeymapDocumentSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static KeymapDocument? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<KeymapDocument>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    public static string Serialize(KeymapDocument document) => JsonSerializer.Serialize(document, Options);
}
