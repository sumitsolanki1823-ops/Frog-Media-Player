using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FrogPlayer.MediaEngine;
using FrogPlayer.UI.ViewModels;
using Microsoft.Win32;

namespace FrogPlayer.App.Dialogs;

public partial class EffectsDialog : Window
{
    private readonly MainPlayerViewModel _viewModel;

    public EffectsDialog(MainPlayerViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private void EqPresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: string presetName })
        {
            _viewModel.Equalizer.SelectPresetCommand.Execute(presetName);
        }
    }

    private async void BookmarksListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (BookmarksListBox.SelectedItem is BookmarkEntry bm)
        {
            await _viewModel.VideoControls.JumpToBookmarkCommand.ExecuteAsync(bm);
        }
    }

    private void BrowseLogoButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select PNG Watermark Logo",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp|All Files|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            _viewModel.VideoControls.WatermarkFilePath = dlg.FileName;
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
