using System.Diagnostics;
using System.IO;
using System.Windows;
using FrogPlayer.Infrastructure.Processes;
using FrogPlayer.Input;
using FrogPlayer.Streaming;
using FrogPlayer.UI.ViewModels;
using Microsoft.Win32;

namespace FrogPlayer.App.Dialogs;

public partial class PreferencesDialog : Window
{
    private readonly IKeybindingService? _keybindings;

    public PreferencesDialog(MainPlayerViewModel viewModel, IKeybindingService? keybindings = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        _keybindings = keybindings;
    }

    private void EditKeybindingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_keybindings is null)
        {
            ToolsDiagText.Text = "Keybinding service unavailable.";
            return;
        }

        _keybindings.EnsureStarterFile();
        Process.Start(new ProcessStartInfo
        {
            FileName = "notepad.exe",
            Arguments = $"\"{_keybindings.FilePath}\"",
            UseShellExecute = true,
        });
        ToolsDiagText.Text = $"Opened {_keybindings.FilePath}";
    }

    private void ReloadKeybindingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_keybindings is null)
        {
            return;
        }

        var loaded = _keybindings.Reload();
        ToolsDiagText.Text = loaded.Warnings.Count > 0
            ? string.Join(" | ", loaded.Warnings)
            : "Custom keyboard shortcuts reloaded.";
    }

    private void CheckToolsButton_Click(object sender, RoutedEventArgs e)
    {
        var ffmpeg = FfmpegExecutableLocator.Resolve("ffmpeg");
        var ffprobe = FfmpegExecutableLocator.Resolve("ffprobe");
        var ytdlp = YtDlpExecutableLocator.Locate();
        var ffmpegOk = File.Exists(ffmpeg) ? $"OK ({ffmpeg})" : "Not found on PATH / WinGet";
        var ffprobeOk = File.Exists(ffprobe) ? $"OK ({ffprobe})" : "Not found on PATH / WinGet";
        var ytdlpOk = File.Exists(ytdlp) ? $"OK ({ytdlp})" : "Optional (not found - needed for YouTube links)";
        ToolsDiagText.Text = $"FFmpeg: {ffmpegOk}\nFFprobe: {ffprobeOk}\nyt-dlp: {ytdlpOk}";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
