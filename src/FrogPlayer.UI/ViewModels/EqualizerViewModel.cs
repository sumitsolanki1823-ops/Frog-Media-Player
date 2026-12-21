using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.AudioEngine;
using FrogPlayer.Domain.Playback;
using FrogPlayer.MediaEngine;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class EqualizerBandViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty]
    private double _gainDb;

    public string FrequencyLabel { get; }

    public EqualizerBandViewModel(double frequencyHz, double initialGainDb, Action onChanged)
    {
        FrequencyLabel = frequencyHz >= 1000
            ? $"{frequencyHz / 1000:0.#}k"
            : $"{frequencyHz:0.#}";
        _gainDb = initialGainDb;
        _onChanged = onChanged;
    }

    partial void OnGainDbChanged(double value) => _onChanged();
}

public sealed partial class EqualizerViewModel : ObservableObject
{
    private readonly IAudioPipeline _audioPipeline;
    private readonly IMediaPlaybackEngine _engine;
    private bool _suppressApply;

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private string _selectedPresetName = "Flat";

    [ObservableProperty]
    private double _preAmpDb;

    public ObservableCollection<EqualizerBandViewModel> Bands { get; } = [];
    public IReadOnlyList<string> PresetNames { get; } = ParametricEqualizer.BuiltInPresets.Keys.ToArray();
    public string PresetCountBadge => $"{PresetNames.Count} presets";

    public EqualizerViewModel(IAudioPipeline audioPipeline, IMediaPlaybackEngine engine)
    {
        ArgumentNullException.ThrowIfNull(audioPipeline);
        ArgumentNullException.ThrowIfNull(engine);

        _audioPipeline = audioPipeline;
        _engine = engine;

        var initial = _audioPipeline.ActivePreset;
        _preAmpDb = initial.PreAmpDb;
        for (int i = 0; i < ParametricEqualizer.IsoBandFrequenciesHz.Length; i++)
        {
            Bands.Add(new EqualizerBandViewModel(
                ParametricEqualizer.IsoBandFrequenciesHz[i],
                initial.BandGainsDb[i],
                ApplyCurrentBands));
        }
    }

    [RelayCommand]
    private void SelectPreset(string? presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName) ||
            !ParametricEqualizer.BuiltInPresets.TryGetValue(presetName, out var preset))
        {
            return;
        }

        _suppressApply = true;
        try
        {
            SelectedPresetName = preset.Name;
            PreAmpDb = preset.PreAmpDb;
            for (int i = 0; i < Bands.Count; i++)
            {
                Bands[i].GainDb = preset.BandGainsDb[i];
            }
        }
        finally
        {
            _suppressApply = false;
        }

        ApplyCurrentBands();
    }

    [RelayCommand]
    private void NextPreset() => CyclePreset(1);

    [RelayCommand]
    private void PreviousPreset() => CyclePreset(-1);

    private void CyclePreset(int delta)
    {
        if (PresetNames.Count == 0)
        {
            return;
        }

        var currentIdx = -1;
        for (int i = 0; i < PresetNames.Count; i++)
        {
            if (string.Equals(PresetNames[i], SelectedPresetName, StringComparison.OrdinalIgnoreCase))
            {
                currentIdx = i;
                break;
            }
        }

        var nextIdx = ((currentIdx < 0 ? 0 : currentIdx) + delta + PresetNames.Count) % PresetNames.Count;
        SelectPreset(PresetNames[nextIdx]);
    }

    [RelayCommand]
    private void ResetFlat() => SelectPreset("Flat");

    partial void OnIsEnabledChanged(bool value) => ApplyCurrentBands();
    partial void OnPreAmpDbChanged(double value) => ApplyCurrentBands();

    private void ApplyCurrentBands()
    {
        if (_suppressApply)
        {
            return;
        }

        if (!IsEnabled)
        {
            _engine.ApplyEqualizer(null);
            return;
        }

        var preset = new EqualizerPreset(
            SelectedPresetName,
            PreAmpDb,
            Bands.Select(static b => b.GainDb).ToArray());

        _audioPipeline.ApplyEqualizerPreset(preset);
        _engine.ApplyEqualizer(_audioPipeline.ActivePreset);
    }
}
