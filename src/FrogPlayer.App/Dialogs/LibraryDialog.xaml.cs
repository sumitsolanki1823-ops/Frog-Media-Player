using System.Windows;
using System.Windows.Input;
using FrogPlayer.Library;
using FrogPlayer.UI.ViewModels;
using Microsoft.Win32;

namespace FrogPlayer.App.Dialogs;

public partial class LibraryDialog : Window
{
    private readonly MainPlayerViewModel _viewModel;

    public LibraryDialog(MainPlayerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private async void ScanFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Select Media Folder to Scan" };
        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.Library.ScanFolderAsync(dialog.FolderName);
        }
    }

    private async void LibraryListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LibraryListBox.SelectedItem is LibraryEntry entry)
        {
            await _viewModel.Library.PlayEntryCommand.ExecuteAsync(entry);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
