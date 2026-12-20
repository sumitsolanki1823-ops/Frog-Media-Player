using System.Windows;
using System.Windows.Threading;
using FrogPlayer.UI.ViewModels;

namespace FrogPlayer.App.Dialogs;

public partial class MediaInfoDialog : Window
{
    private readonly MainPlayerViewModel _viewModel;
    private readonly DispatcherTimer _statsTimer;

    public MediaInfoDialog(MainPlayerViewModel viewModel, int initialTabIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        InfoTabs.SelectedIndex = Math.Clamp(initialTabIndex, 0, 2);

        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _statsTimer.Tick += (_, _) => _viewModel.VideoControls.RefreshLiveStatistics();
        Loaded += MediaInfoDialog_Loaded;
        Closed += MediaInfoDialog_Closed;
    }

    private async void MediaInfoDialog_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.VideoControls.InspectMediaInfoAsync();
        _statsTimer.Start();
    }

    private void MediaInfoDialog_Closed(object? sender, EventArgs e) => _statsTimer.Stop();

    public void SelectTab(int tabIndex) => InfoTabs.SelectedIndex = Math.Clamp(tabIndex, 0, 2);

    private void CopyReportButton_Click(object sender, RoutedEventArgs e)
    {
        var report = string.IsNullOrWhiteSpace(_viewModel.VideoControls.MediaInfoReport)
            ? _viewModel.VideoControls.InfoCodecDetails
            : $"{_viewModel.VideoControls.MediaInfoReport}\n\n{_viewModel.VideoControls.InfoCodecDetails}";

        Clipboard.SetText(report);
        _viewModel.VideoControls.MetadataSaveStatus = "Codec report copied to clipboard.";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
