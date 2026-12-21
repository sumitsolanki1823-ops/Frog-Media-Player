using System.Windows;
using System.Windows.Controls;

namespace FrogPlayer.App.Dialogs;

public sealed record ShortcutEntry(string Category, string Keys, string Description);

public partial class ShortcutsDialog : Window
{
    private static readonly ShortcutEntry[] AllShortcuts =
    [
        new("Media", "Ctrl+O", "Open file(s)"),
        new("Media", "Ctrl+Shift+O", "Open multiple files dialog"),
        new("Media", "Ctrl+F", "Open folder recursively"),
        new("Media", "Ctrl+D", "Open disc (DVD / Audio CD / Blu-ray)"),
        new("Media", "Ctrl+N", "Open network stream"),
        new("Media", "Ctrl+C", "Open capture / record device"),
        new("Media", "Ctrl+V", "Open location or URL from clipboard"),
        new("Media", "Ctrl+Y / Ctrl+S", "Save playlist (.m3u8 / .pls / .xspf)"),
        new("Media", "Ctrl+R", "Convert / Save wizard"),
        new("Media", "Ctrl+Q", "Quit Frog Player"),

        new("Playback", "Space", "Play / Pause"),
        new("Playback", "S", "Stop playback"),
        new("Playback", "P / N", "Previous / Next playlist item"),
        new("Playback", "E", "Step to next frame"),
        new("Playback", "Left / Right", "Seek backward / forward 5s"),
        new("Playback", "Shift+Left / Right", "Short seek 3s"),
        new("Playback", "Alt+Left / Right", "Seek 10s"),
        new("Playback", "Ctrl+Left / Right", "Medium seek 60s"),
        new("Playback", "Ctrl+Alt+Left / Right", "Long seek 5 min"),
        new("Playback", "[ / ] / =", "Slower / Faster / Normal 1.0x speed"),
        new("Playback", "Ctrl+T", "Jump to specific time"),
        new("Playback", "Ctrl+B", "Create bookmark at current time"),
        new("Playback", "Shift+P / Shift+N", "Previous / Next chapter"),
        new("Playback", "L / R", "Cycle Repeat mode / Toggle Shuffle"),
        new("Playback", "T", "Show current time / duration OSD"),
        new("Playback", "Media Keys", "Hardware Play/Pause, Stop, Next, Prev, Mute, Vol"),

        new("Audio", "Up / Down / Wheel", "Volume +5% / -5%"),
        new("Audio", "M", "Mute / Unmute"),
        new("Audio", "B", "Cycle audio track"),
        new("Audio", "Shift+A", "Cycle WASAPI audio output device"),
        new("Audio", "J / K", "Audio delay -50 ms / +50 ms"),

        new("Video", "F / F11 / Double-Click", "Toggle Fullscreen (Esc exits)"),
        new("Video", "A / C / Z / D", "Cycle Aspect Ratio / Crop / Zoom / Deinterlace"),
        new("Video", "Shift+D", "Toggle deinterlace"),
        new("Video", "Shift+S", "Take video snapshot (PNG)"),
        new("Video", "Shift+R", "Record active stream or desktop"),

        new("Subtitles", "V", "Cycle subtitle track"),
        new("Subtitles", "Shift+V", "Enable / Disable subtitles"),
        new("Subtitles", "G / H", "Subtitle delay -50 ms / +50 ms"),

        new("View & Tools", "Ctrl+L", "Toggle Playlist drawer"),
        new("View & Tools", "Ctrl+H", "Toggle Minimal interface"),
        new("View & Tools", "Ctrl+Shift+M", "Toggle Compact Mini-Player (always on top)"),
        new("View & Tools", "Ctrl+E", "Adjustments, EQ & Video Effects"),
        new("View & Tools", "Ctrl+I / Ctrl+J", "Media & Codec Information"),
        new("View & Tools", "Ctrl+M", "Messages (Engine logs)"),
        new("View & Tools", "Ctrl+P", "Preferences"),
        new("View & Tools", "F1 / Shift+F1", "Keyboard Shortcuts / About Frog Player"),
    ];

    public ShortcutsDialog()
    {
        InitializeComponent();
        ApplyFilter(string.Empty);
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void ApplyFilter(string rawQuery)
    {
        var query = rawQuery?.Trim() ?? string.Empty;
        SearchPlaceholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var filtered = query.Length == 0
            ? AllShortcuts
            : AllShortcuts
                .Where(s =>
                    s.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.Keys.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToArray();

        ShortcutsList.ItemsSource = filtered;
        CountBadge.Text = $"{filtered.Length} of {AllShortcuts.Length} shortcuts";
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        ApplyFilter(SearchBox.Text);

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
