using System.Diagnostics;
using System.Globalization;
using System.Windows;
using FrogPlayer.Infrastructure.Updates;

namespace FrogPlayer.App.Dialogs;

public partial class UpdateDialog : Window, IDisposable
{
    private readonly UpdateService _updateService;
    private readonly UpdateAvailability _availability;
    private readonly Action<string> _dismiss;
    private readonly bool _notifyBeforeInstalling;
    private CancellationTokenSource? _downloadCancellation;
    private string? _verifiedInstallerPath;

    public UpdateDialog(
        UpdateService updateService,
        UpdateAvailability availability,
        Action<string> dismiss,
        bool notifyBeforeInstalling = true)
    {
        InitializeComponent();
        _updateService = updateService;
        _availability = availability;
        _dismiss = dismiss;
        _notifyBeforeInstalling = notifyBeforeInstalling;

        CurrentVersionText.Text = availability.InstalledVersion.ToString();
        LatestVersionText.Text = availability.LatestVersion.ToString();
        ReleaseDateText.Text = availability.Manifest.ReleaseDate ?? "Not specified";
        UpdateSizeText.Text = availability.Manifest.FileSize > 0
            ? $"{availability.Manifest.FileSize / 1024d / 1024d:0.1} MB"
            : "Unknown";
        ReleaseNotesList.ItemsSource = availability.Manifest.ReleaseNotes.Count > 0
            ? availability.Manifest.ReleaseNotes
            : new[] { "No release notes were provided." };
        if (availability.Manifest.Mandatory)
        {
            LaterButton.Visibility = Visibility.Collapsed;
        }
    }

    private async Task InstallVerifiedUpdateAsync(string installerPath)
    {
        try
        {
            StatusText.Text = "Installing and restarting...";
            DownloadButton.IsEnabled = false;
            LaterButton.IsEnabled = false;
            await _updateService.InstallAsync(
                _availability,
                installerPath,
                _downloadCancellation?.Token ?? CancellationToken.None).ConfigureAwait(true);
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            DownloadButton.Content = "Retry";
            DownloadButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
        }
    }

    public void StartDownload() => DownloadButton_Click(this, new RoutedEventArgs());

    private async void DownloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_verifiedInstallerPath is not null)
        {
            await InstallVerifiedUpdateAsync(_verifiedInstallerPath).ConfigureAwait(true);
            return;
        }

        if (_downloadCancellation is not null)
        {
            _downloadCancellation.Cancel();
            return;
        }

        _downloadCancellation = new CancellationTokenSource();
        DownloadButton.Content = "Cancel";
        DownloadProgress.Visibility = Visibility.Visible;
        StatusText.Text = "Downloading update...";

        try
        {
            var progress = new Progress<UpdateDownloadProgress>(value =>
            {
                DownloadProgress.Value = value.Percent;
                var speed = value.BytesPerSecond > 0
                    ? $"{value.BytesPerSecond / 1024d / 1024d:0.1} MB/s"
                    : "Calculating...";
                var remaining = value.EstimatedRemaining.HasValue
                    ? $", {value.EstimatedRemaining.Value:mm\\:ss} remaining"
                    : string.Empty;
                StatusText.Text =
                    $"Downloading: {value.Percent:0.0}%  |  {speed}{remaining}";
            });

            var installerPath = await _updateService.DownloadAndVerifyAsync(
                _availability,
                progress,
                _downloadCancellation.Token).ConfigureAwait(true);

            if (_notifyBeforeInstalling)
            {
                _verifiedInstallerPath = installerPath;
                StatusText.Text = "Verified successfully. Ready to install and restart.";
                DownloadButton.Content = "Install & Restart";
                DownloadButton.IsEnabled = true;
                return;
            }

            await InstallVerifiedUpdateAsync(installerPath).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Download cancelled. You can retry at any time.";
            DownloadButton.Content = "Retry";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            DownloadButton.Content = "Retry";
        }
        finally
        {
            _downloadCancellation?.Dispose();
            _downloadCancellation = null;
            DownloadButton.IsEnabled = true;
        }
    }

    private void NotesButton_Click(object sender, RoutedEventArgs e)
    {
        var url = _availability.Manifest.ReleasePageUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            url = "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases";
        }
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }

    private void LaterButton_Click(object sender, RoutedEventArgs e)
    {
        _dismiss(_availability.Manifest.LatestVersion);
        Close();
    }

    public void Dispose()
    {
        _downloadCancellation?.Cancel();
        _downloadCancellation?.Dispose();
        _downloadCancellation = null;
        GC.SuppressFinalize(this);
    }
}
