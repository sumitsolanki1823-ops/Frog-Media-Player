using System.Windows;
using FrogPlayer.UI.ViewModels;
using Microsoft.Win32;

namespace FrogPlayer.App.Dialogs;

public partial class MessagesDialog : Window
{
    private readonly MainPlayerViewModel _viewModel;

    public MessagesDialog(MainPlayerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private void CopyLogsButton_Click(object sender, RoutedEventArgs e)
    {
        var text = string.Join(Environment.NewLine, _viewModel.VideoControls.FilteredLogMessages);
        Clipboard.SetText(string.IsNullOrEmpty(text) ? "(No log messages)" : text);
        LogActionStatus.Text = "Copied to clipboard.";
    }

    private void SaveLogButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save Engine Logs",
            FileName = $"frogplayer-messages-{DateTime.Now:yyyyMMdd-HHmmss}.log",
            Filter = "Log Files|*.log;*.txt|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true && _viewModel.VideoControls.ExportLogsToFile(dlg.FileName))
        {
            LogActionStatus.Text = $"Saved {System.IO.Path.GetFileName(dlg.FileName)}";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
