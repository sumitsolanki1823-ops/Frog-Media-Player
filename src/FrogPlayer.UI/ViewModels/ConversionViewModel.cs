using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Timers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Conversion;
using Timer = System.Timers.Timer;

namespace FrogPlayer.UI.ViewModels;

public sealed partial class ConversionViewModel : ObservableObject, IDisposable
{
    private readonly IMediaConverter _converter;
    private readonly IRecordingService? _recordingService;
    private readonly IUiDispatcher _dispatcher;
    private CancellationTokenSource? _jobCts;
    private Timer? _recordTimer;
    private DateTime _recordStartedUtc;

    [ObservableProperty]
    private string _inputPath = string.Empty;

    [ObservableProperty]
    private string _outputPath = string.Empty;

    [ObservableProperty]
    private ConversionPreset _selectedPreset = FfmpegMediaConverter.BuiltInPresets[0];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartConversionCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelConversionCommand))]
    private bool _isConverting;

    [ObservableProperty]
    private string _statusMessage = "Select a source file and preset to convert with FFmpeg.";

    [ObservableProperty]
    private string _progressDetails = string.Empty;

    [ObservableProperty]
    private int _captureFps = 30;

    [ObservableProperty]
    private string _recordAudioDevice = string.Empty;

    [ObservableProperty]
    private string _recordingOutputPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        "FrogPlayer",
        "FrogCapture.mp4");

    [ObservableProperty]
    private string _recordStreamUrl = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartDesktopRecordingCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartCameraRecordingCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartStreamRecordingCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopRecordingCommand))]
    private bool _isRecording;

    [ObservableProperty]
    private string _recordingElapsed = "00:00:00";

    [ObservableProperty]
    private string _recordingStatus = "Ready to capture desktop, camera, or network stream via FFmpeg.";

    [ObservableProperty]
    private string _selectedVideoDevice = string.Empty;

    [ObservableProperty]
    private string _selectedAudioDevice = "(None - Video Only)";

    public ObservableCollection<string> VideoCaptureDevices { get; } = [];
    public ObservableCollection<string> AudioCaptureDevices { get; } = ["(None - Video Only)"];
    public IReadOnlyList<ConversionPreset> Presets { get; } = FfmpegMediaConverter.BuiltInPresets;

    public ConversionViewModel(
        IMediaConverter converter,
        IUiDispatcher dispatcher,
        IRecordingService? recordingService = null)
    {
        ArgumentNullException.ThrowIfNull(converter);
        ArgumentNullException.ThrowIfNull(dispatcher);
        _converter = converter;
        _dispatcher = dispatcher;
        _recordingService = recordingService;
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartConversionAsync()
    {
        _jobCts = new CancellationTokenSource();
        IsConverting = true;
        StatusMessage = $"Converting with {SelectedPreset.Id}...";
        ProgressDetails = "Starting FFmpeg...";

        var progress = new Progress<TranscodeProgress>(p =>
        {
            _dispatcher.Invoke(() =>
                ProgressDetails = $"Processed: {p.ProcessedDuration:hh\\:mm\\:ss} | Speed: {p.SpeedMultiplier:0.0}x");
        });

        try
        {
            var result = await _converter.ConvertAsync(InputPath, OutputPath, SelectedPreset, progress, _jobCts.Token)
                .ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                StatusMessage = result.IsSuccess
                    ? $"Completed: {Path.GetFileName(result.Value)}"
                    : $"Failed: {result.Error.Message}";
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsConverting = false);
            _jobCts.Dispose();
            _jobCts = null;
        }
    }

    private bool CanStart() => !IsConverting && !string.IsNullOrWhiteSpace(InputPath) && !string.IsNullOrWhiteSpace(OutputPath);

    [RelayCommand(CanExecute = nameof(IsConverting))]
    private void CancelConversion() => _jobCts?.Cancel();

    [RelayCommand]
    private async Task RefreshCaptureDevicesAsync(CancellationToken cancellationToken)
    {
        if (_recordingService is null)
        {
            return;
        }

        _dispatcher.Invoke(() => RecordingStatus = "Scanning DirectShow capture devices via FFmpeg...");
        var inventory = await _recordingService.DiscoverCaptureDevicesAsync(cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() =>
        {
            VideoCaptureDevices.Clear();
            foreach (var v in inventory.VideoDevices)
            {
                VideoCaptureDevices.Add(v);
            }

            SelectedVideoDevice = VideoCaptureDevices.FirstOrDefault() ?? string.Empty;

            AudioCaptureDevices.Clear();
            AudioCaptureDevices.Add("(None - Video Only)");
            foreach (var a in inventory.AudioDevices)
            {
                AudioCaptureDevices.Add(a);
            }

            SelectedAudioDevice = AudioCaptureDevices.FirstOrDefault() ?? "(None - Video Only)";
            RecordingStatus = $"Detected {inventory.VideoDevices.Count} camera(s), {inventory.AudioDevices.Count} audio input(s).";
        });
    }

    [RelayCommand(CanExecute = nameof(CanStartRecording))]
    private async Task StartCameraRecordingAsync(CancellationToken cancellationToken)
    {
        if (_recordingService is null)
        {
            RecordingStatus = "Recording service is unavailable.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedVideoDevice))
        {
            RecordingStatus = "No DirectShow camera selected. Click Scan Devices first.";
            return;
        }

        var target = BuildTimestampedRecordingPath(RecordingOutputPath);
        var audio = string.IsNullOrWhiteSpace(RecordAudioDevice) ? null : RecordAudioDevice.Trim();
        var result = await _recordingService.StartCameraRecordingAsync(
            target,
            SelectedVideoDevice,
            CaptureFps,
            audio,
            cancellationToken).ConfigureAwait(false);

        _dispatcher.Invoke(() =>
        {
            if (result.IsSuccess)
            {
                BeginRecordingTimer();
                IsRecording = true;
                RecordingStatus = $"REC camera ({SelectedVideoDevice}) -> {Path.GetFileName(result.Value)}";
            }
            else
            {
                RecordingStatus = $"Camera recording failed: {result.Error.Message}";
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanStartRecording))]
    private async Task StartDesktopRecordingAsync(CancellationToken cancellationToken)
    {
        if (_recordingService is null)
        {
            RecordingStatus = "Recording service is unavailable.";
            return;
        }

        var target = BuildTimestampedRecordingPath(RecordingOutputPath);
        var result = await _recordingService.StartDesktopRecordingAsync(
            target,
            CaptureFps,
            string.IsNullOrWhiteSpace(RecordAudioDevice) ? null : RecordAudioDevice.Trim(),
            cancellationToken).ConfigureAwait(false);

        _dispatcher.Invoke(() =>
        {
            if (result.IsSuccess)
            {
                BeginRecordingTimer();
                IsRecording = true;
                RecordingStatus = $"REC desktop ({CaptureFps} fps) -> {Path.GetFileName(result.Value)}";
            }
            else
            {
                RecordingStatus = $"Recording failed: {result.Error.Message}";
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanStartRecording))]
    private async Task StartStreamRecordingAsync(CancellationToken cancellationToken)
    {
        if (_recordingService is null)
        {
            RecordingStatus = "Recording service is unavailable.";
            return;
        }

        var target = BuildTimestampedRecordingPath(RecordingOutputPath);
        var result = await _recordingService.StartStreamRecordingAsync(RecordStreamUrl, target, cancellationToken)
            .ConfigureAwait(false);

        _dispatcher.Invoke(() =>
        {
            if (result.IsSuccess)
            {
                BeginRecordingTimer();
                IsRecording = true;
                RecordingStatus = $"REC stream -> {Path.GetFileName(result.Value)}";
            }
            else
            {
                RecordingStatus = $"Stream record failed: {result.Error.Message}";
            }
        });
    }

    private bool CanStartRecording() => !IsRecording && _recordingService is not null;

    [RelayCommand(CanExecute = nameof(IsRecording))]
    private async Task StopRecordingAsync(CancellationToken cancellationToken)
    {
        if (_recordingService is null)
        {
            return;
        }

        StopRecordingTimer();
        var result = await _recordingService.StopRecordingAsync(cancellationToken).ConfigureAwait(false);

        _dispatcher.Invoke(() =>
        {
            IsRecording = false;
            RecordingStatus = result.IsSuccess
                ? $"Saved recording: {result.Value}"
                : $"Stop error: {result.Error.Message}";
        });
    }

    partial void OnInputPathChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(OutputPath))
        {
            var dir = Path.GetDirectoryName(value) ?? string.Empty;
            var stem = Path.GetFileNameWithoutExtension(value);
            OutputPath = Path.Combine(dir, $"{stem}_converted{SelectedPreset.ContainerExtension}");
        }

        StartConversionCommand.NotifyCanExecuteChanged();
    }

    partial void OnOutputPathChanged(string value) => StartConversionCommand.NotifyCanExecuteChanged();

    partial void OnSelectedAudioDeviceChanged(string value)
    {
        RecordAudioDevice = string.IsNullOrWhiteSpace(value) || value.StartsWith("(None", StringComparison.Ordinal)
            ? string.Empty
            : value;
    }

    partial void OnSelectedPresetChanged(ConversionPreset value)
    {
        if (!string.IsNullOrWhiteSpace(OutputPath))
        {
            OutputPath = Path.ChangeExtension(OutputPath, value.ContainerExtension);
        }
    }

    private static string BuildTimestampedRecordingPath(string configuredPath)
    {
        var basePath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "FrogPlayer", "FrogCapture.mp4")
            : Path.GetFullPath(configuredPath);
        var dir = Path.GetDirectoryName(basePath) ?? Path.GetTempPath();
        var stem = Path.GetFileNameWithoutExtension(basePath);
        return Path.Combine(dir, $"{stem}_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
    }

    private void BeginRecordingTimer()
    {
        StopRecordingTimer();
        _recordStartedUtc = DateTime.UtcNow;
        RecordingElapsed = "00:00:00";
        _recordTimer = new Timer(1000);
        _recordTimer.Elapsed += OnRecordTick;
        _recordTimer.Start();
    }

    private void StopRecordingTimer()
    {
        if (_recordTimer is not null)
        {
            _recordTimer.Stop();
            _recordTimer.Elapsed -= OnRecordTick;
            _recordTimer.Dispose();
            _recordTimer = null;
        }
    }

    private void OnRecordTick(object? sender, ElapsedEventArgs e)
    {
        var elapsed = DateTime.UtcNow - _recordStartedUtc;
        _dispatcher.Invoke(() => RecordingElapsed = elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture));
    }

    public void Dispose()
    {
        StopRecordingTimer();
        _jobCts?.Cancel();
        _jobCts?.Dispose();
        _jobCts = null;
    }
}
