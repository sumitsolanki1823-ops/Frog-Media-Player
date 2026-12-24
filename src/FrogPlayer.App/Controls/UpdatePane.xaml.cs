using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FrogPlayer.UI.ViewModels;

namespace FrogPlayer.App.Controls;

public partial class UpdatePane : UserControl
{
    private UpdateViewModel? _currentVm;
    private static readonly Regex SecurityWordRegex = new("(security)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Brush SecurityHighlightBrush = CreateFrozenBrush("#F87171");

    public UpdatePane()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_currentVm is not null)
        {
            _currentVm.PropertyChanged -= OnVmPropertyChanged;
        }

        _currentVm = e.NewValue as UpdateViewModel;
        if (_currentVm is not null)
        {
            _currentVm.PropertyChanged += OnVmPropertyChanged;
            RenderDescription(_currentVm.Description);
        }
        else
        {
            RenderDescription(string.Empty);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UpdateViewModel.Description) && _currentVm is not null)
        {
            RenderDescription(_currentVm.Description);
        }
    }

    /// <summary>
    /// Highlights occurrences of "security" in red — matching VLC 4's UpdatePane.qml behavior.
    /// </summary>
    private void RenderDescription(string rawText)
    {
        DescriptionTextBlock.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return;
        }

        var parts = SecurityWordRegex.Split(rawText);
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                continue;
            }

            if (string.Equals(part, "security", StringComparison.OrdinalIgnoreCase))
            {
                DescriptionTextBlock.Inlines.Add(new Run(part)
                {
                    Foreground = SecurityHighlightBrush,
                    FontWeight = FontWeights.SemiBold,
                });
            }
            else
            {
                DescriptionTextBlock.Inlines.Add(new Run(part));
            }
        }
    }

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
