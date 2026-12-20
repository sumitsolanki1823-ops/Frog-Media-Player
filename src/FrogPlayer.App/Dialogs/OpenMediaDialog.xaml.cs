using System.IO;
using System.Windows;
using System.Windows.Input;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;
using FrogPlayer.UI.ViewModels;
using Microsoft.Win32;

namespace FrogPlayer.App.Dialogs;

public partial class OpenMediaDialog : Window
{
    private readonly MainPlayerViewModel _viewModel;

    public OpenMediaDialog(MainPlayerViewModel viewModel, int initialTabIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        SelectTab(initialTabIndex);
    }

    public void SelectTab(int tabIndex)
    {
        var clamped = Math.Clamp(tabIndex, 0, 4);
        MediaTabs.SelectedIndex = clamped;
        if (clamped == 4 &&
            string.IsNullOrWhiteSpace(_viewModel.Conversion.InputPath) &&
            _viewModel.Playlist.CurrentItem is { } active &&
            File.Exists(active.SourceUri))
        {
            _viewModel.Conversion.InputPath = active.SourceUri;
        }
        else if (clamped == 3 && _viewModel.Conversion.VideoCaptureDevices.Count == 0)
        {
            _ = _viewModel.Conversion.RefreshCaptureDevicesCommand.ExecuteAsync(null);
        }
    }

    private void AddFilesButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Media Files",
            Multiselect = true,
            Filter = "Media & Playlists|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.flv;*.m4v;*.ts;*.m2ts;*.mts;*.mpg;*.mpeg;*.vob;*.3gp;*.ogv;*.mp3;*.flac;*.wav;*.aac;*.m4a;*.ogg;*.opus;*.wma;*.alac;*.aiff;*.m3u;*.m3u8;*.pls;*.xspf|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            AddSelectedPaths(dlg.FileNames);
        }
    }

    private void AddSelectedPaths(IEnumerable<string> paths)
    {
        foreach (var f in paths)
        {
            if (!string.IsNullOrWhiteSpace(f) && !SelectedFilesList.Items.Contains(f))
            {
                SelectedFilesList.Items.Add(f);
            }
        }
    }

    private void SelectedFilesList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void SelectedFilesList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            AddSelectedPaths(files);
        }
    }

    private void RemoveFileButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFilesList.SelectedItem is not null)
        {
            SelectedFilesList.Items.Remove(SelectedFilesList.SelectedItem);
        }
    }

    private void BrowseSubtitleButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Subtitle File",
            Filter = "Subtitle Files|*.srt;*.vtt;*.ass;*.ssa;*.sub;*.smi;*.ttml;*.dfxp;*.sup;*.idx|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            SubtitlePathBox.Text = dlg.FileName;
        }
    }

    private async void PlayFilesButton_Click(object sender, RoutedEventArgs e) =>
        await CommitSelectedFilesAsync(autoPlay: true);

    private async void EnqueueFilesButton_Click(object sender, RoutedEventArgs e) =>
        await CommitSelectedFilesAsync(autoPlay: false);

    private async Task CommitSelectedFilesAsync(bool autoPlay)
    {
        var paths = SelectedFilesList.Items.Cast<string>().ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await _viewModel.Playlist.AddPathsAsync(paths, autoPlayFirst: autoPlay);
        if (UseSubtitleCheck.IsChecked == true && !string.IsNullOrWhiteSpace(SubtitlePathBox.Text))
        {
            var result = await _viewModel.Subtitles.LoadSubtitleFileAsync(SubtitlePathBox.Text);
            if (result.Warning is not null)
            {
                MessageBox.Show(this, result.Warning, "Subtitle", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        if (autoPlay)
        {
            Close();
        }
    }

    private void BrowseDiscFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select Disc Drive or VIDEO_TS Folder" };
        if (dlg.ShowDialog(this) == true)
        {
            DiscPathBox.Text = dlg.FolderName;
        }
    }

    private async void PlayDiscButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DiscPathBox.Text))
        {
            return;
        }

        var scheme = BlurayRadio.IsChecked == true
            ? "bluray:///"
            : (AudioCdRadio.IsChecked == true ? "cdda:///" : "dvd:///");
        var target = DiscPathBox.Text.Trim().Replace('\\', '/');
        await _viewModel.OpenDiscLocationAsync(scheme + target, $"Disc ({DiscPathBox.Text.Trim()})");
        Close();
    }

    private async void NetworkUrlBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await StartNetworkStreamAndCloseAsync();
        }
    }

    private async void EnqueueNetworkButton_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.Streaming.EnqueueStreamCommand.ExecuteAsync(null);

    private async void PlayNetworkButton_Click(object sender, RoutedEventArgs e) =>
        await StartNetworkStreamAndCloseAsync();

    private async Task StartNetworkStreamAndCloseAsync()
    {
        await _viewModel.Streaming.OpenStreamCommand.ExecuteAsync(null);
        if (_viewModel.Streaming.IsLastOpenSucceeded)
        {
            Close();
        }
    }

    private void BrowseRecordOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Choose Capture Output File Base",
            FileName = string.IsNullOrWhiteSpace(_viewModel.Conversion.RecordingOutputPath)
                ? "FrogCapture.mp4"
                : Path.GetFileName(_viewModel.Conversion.RecordingOutputPath),
            Filter = "MP4 Video|*.mp4|MKV Video|*.mkv|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            _viewModel.Conversion.RecordingOutputPath = dlg.FileName;
        }
    }

    private void BrowseConvertOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var ext = _viewModel.Conversion.SelectedPreset.ContainerExtension;
        var dlg = new SaveFileDialog
        {
            Title = "Select Converted Output File",
            FileName = string.IsNullOrWhiteSpace(_viewModel.Conversion.OutputPath)
                ? $"converted{ext}"
                : Path.GetFileName(_viewModel.Conversion.OutputPath),
            Filter = $"Target Media (*{ext})|*{ext}|MP4|*.mp4|MKV|*.mkv|WebM|*.webm|FLAC|*.flac|MP3|*.mp3|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            _viewModel.Conversion.OutputPath = dlg.FileName;
        }
    }

    private void BrowseConvertInputButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select Media File to Convert",
            Filter = "Media Files|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.mp3;*.flac;*.wav|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            _viewModel.Conversion.InputPath = dlg.FileName;
        }
    }

    private async void DiscoveredServicesList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DiscoveredServicesList.SelectedItem is DiscoveredServiceMedia item)
        {
            await _viewModel.Streaming.OpenDiscoveredServiceCommand.ExecuteAsync(item);
            Close();
        }
    }


    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
