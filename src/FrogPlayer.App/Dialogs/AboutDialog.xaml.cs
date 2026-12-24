using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;

namespace FrogPlayer.App.Dialogs;

public partial class AboutDialog : Window
{
    private const string RepoUrl = "https://github.com/sumitsolanki1823-ops/Frog-Media-Player";
    private const string PrivacyUrl = "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/blob/main/PRIVACY.md";
    private readonly string _diagnosticsText;
    private readonly Func<Task>? _checkForUpdates;

    public AboutDialog(Func<Task>? checkForUpdates = null)
    {
        InitializeComponent();
        _checkForUpdates = checkForUpdates;

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.1.3.0";
        var arch = RuntimeInformation.ProcessArchitecture.ToString();
        var framework = RuntimeInformation.FrameworkDescription;
        var os = RuntimeInformation.OSDescription;

        VersionText.Text = $"Version {version} ({arch})";
        _diagnosticsText =
            $"App: Frog Media Player {version} ({arch})\n" +
            $"Runtime: {framework}\n" +
            $"OS: {os}\n" +
            $"Engine: LibVLCSharp / LibVLC + FFmpeg";
        RuntimeInfoText.Text = _diagnosticsText;
    }

    private void CopyInfo_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_diagnosticsText);
        CopyStatusText.Text = "System info copied to clipboard.";
    }

    private void OpenPrivacy_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(PrivacyUrl);

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(RepoUrl);

    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_checkForUpdates is null)
        {
            return;
        }

        Close();
        await _checkForUpdates().ConfigureAwait(true);
    }

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            // Browser launch failed; ignore silently in UI link handler.
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
