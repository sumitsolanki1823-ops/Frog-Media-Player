using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrogPlayer.Core.Abstractions;

namespace FrogPlayer.UI.ViewModels;

/// <summary>
/// Mirrors VLC 4's UpdateModel (modules/gui/qt/dialogs/help/help.hpp + UpdatePane.qml).
/// Drives the inline update notification bar with Checking / UpToDate / NeedUpdate /
/// CheckFailed / Downloading / Verifying / ReadyToInstall states.
/// </summary>
public sealed partial class UpdateViewModel : ObservableObject, IDisposable
{
    private readonly IVlcUpdateEngine? _updateEngine;
    private readonly SettingsViewModel _settings;
    private readonly IUiDispatcher? _dispatcher;
    private readonly Version _installedVersion;
    private CancellationTokenSource? _downloadCts;
    private string? _verifiedInstallerPath;
    private int _disposed;

    public event EventHandler? CloseRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckingOrBusy))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(CanRecheck))]
    [NotifyPropertyChangedFor(nameof(CanCancelDownload))]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(ShowProgressBar))]
    [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))]
    [NotifyPropertyChangedFor(nameof(IsHighlightedBanner))]
    [NotifyPropertyChangedFor(nameof(BannerBadgeText))]
    [NotifyPropertyChangedFor(nameof(HasPendingUpdate))]
    [NotifyPropertyChangedFor(nameof(PendingUpdateBadgeText))]
    [NotifyPropertyChangedFor(nameof(HeadlineText))]
    private VlcUpdateStatus _status = VlcUpdateStatus.Unchecked;

    [ObservableProperty]
    private bool _isPaneVisible;

    [ObservableProperty]
    private bool _isDetailsExpanded;

    [ObservableProperty]
    private bool _explicitCheck;

    [ObservableProperty]
    private string _latestVersionText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private double _progressFraction;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingUpdate))]
    [NotifyPropertyChangedFor(nameof(PendingUpdateBadgeText))]
    private VlcUpdateRelease? _availableRelease;

    public bool HasPendingUpdate => AvailableRelease is not null;
    public string PendingUpdateBadgeText => AvailableRelease is not null
        ? $"⬆ Update {AvailableRelease.FormattedVersion}"
        : string.Empty;
    public bool IsHighlightedBanner => Status is VlcUpdateStatus.NeedUpdate or VlcUpdateStatus.ReadyToInstall or VlcUpdateStatus.Downloading;
    public string BannerBadgeText => Status switch
    {
        VlcUpdateStatus.NeedUpdate => "UPDATE AVAILABLE",
        VlcUpdateStatus.ReadyToInstall => "READY TO INSTALL",
        VlcUpdateStatus.Downloading => "DOWNLOADING",
        VlcUpdateStatus.Verifying => "VERIFYING",
        VlcUpdateStatus.UpToDate => "UP TO DATE",
        VlcUpdateStatus.CheckFailed or VlcUpdateStatus.InstallFailed => "UPDATE ERROR",
        _ => "UPDATES",
    };

    public string InstalledVersionText =>
        _installedVersion.Revision > 0
            ? $"{_installedVersion.Major}.{_installedVersion.Minor}.{_installedVersion.Build}.{_installedVersion.Revision}"
            : $"{Math.Max(0, _installedVersion.Major)}.{Math.Max(0, _installedVersion.Minor)}.{Math.Max(0, _installedVersion.Build)}";

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool IsCheckingOrBusy => Status is VlcUpdateStatus.Checking or VlcUpdateStatus.Downloading or VlcUpdateStatus.Verifying;
    public bool CanRecheck => Status is not (VlcUpdateStatus.Checking or VlcUpdateStatus.Downloading or VlcUpdateStatus.Verifying);
    public bool CanDownload => Status == VlcUpdateStatus.NeedUpdate && AvailableRelease is not null;
    public bool CanCancelDownload => Status == VlcUpdateStatus.Downloading;
    public bool CanInstall => Status == VlcUpdateStatus.ReadyToInstall && !string.IsNullOrWhiteSpace(_verifiedInstallerPath);
    public bool ShowProgressBar => Status is VlcUpdateStatus.Checking or VlcUpdateStatus.Downloading or VlcUpdateStatus.Verifying;
    public bool IsProgressIndeterminate => Status is VlcUpdateStatus.Checking or VlcUpdateStatus.Verifying;
    public bool HasSecurityNotice => Description.Contains("security", StringComparison.OrdinalIgnoreCase);

    public string HeadlineText => Status switch
    {
        VlcUpdateStatus.Checking => "Checking for Frog Player updates...",
        VlcUpdateStatus.NeedUpdate => $"Frog Player {LatestVersionText} is available (you have {InstalledVersionText})",
        VlcUpdateStatus.UpToDate => _updateEngine?.IsPackagedStoreBuild == true
            ? $"Frog Player {InstalledVersionText} is managed by Microsoft Store."
            : $"You have the latest version of Frog Player: {InstalledVersionText}.",
        VlcUpdateStatus.Downloading => string.IsNullOrWhiteSpace(ProgressText)
            ? $"Downloading Frog Player {LatestVersionText}..."
            : ProgressText,
        VlcUpdateStatus.Verifying => "Verifying downloaded installer integrity (SHA-256)...",
        VlcUpdateStatus.ReadyToInstall => $"Verified (SHA-256) — Frog Player {LatestVersionText} is ready. Close and install now?",
        VlcUpdateStatus.InstallFailed => string.IsNullOrWhiteSpace(ErrorMessage)
            ? "Could not launch the downloaded installer."
            : ErrorMessage,
        VlcUpdateStatus.CheckFailed => string.IsNullOrWhiteSpace(ErrorMessage)
            ? "An error occurred while checking for updates."
            : $"Update check failed: {ErrorMessage}",
        _ => "Check for Frog Player updates.",
    };

    public UpdateViewModel(
        SettingsViewModel settings,
        IVlcUpdateEngine? updateEngine = null,
        IUiDispatcher? dispatcher = null,
        Version? installedVersion = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _updateEngine = updateEngine;
        _dispatcher = dispatcher;
        _installedVersion = installedVersion ?? new Version(0, 1, 3, 0);
    }

    public bool ShouldRunScheduledAutoCheck(DateTimeOffset nowUtc)
    {
        if (!_settings.EnableUpdateNotifications || _updateEngine?.IsPackagedStoreBuild == true)
        {
            return false;
        }

        if (_settings.UpdateCheckIntervalDays <= 0 || _settings.LastUpdateCheckUtc is null)
        {
            return true;
        }

        return (nowUtc - _settings.LastUpdateCheckUtc.Value).TotalDays >= _settings.UpdateCheckIntervalDays;
    }

    public Task CheckForUpdatesAsync(bool explicitCheck, CancellationToken cancellationToken = default)
    {
        return CheckCoreAsync(explicitCheck, cancellationToken);
    }

    [RelayCommand]
    private Task CheckForUpdatesExplicitAsync(CancellationToken cancellationToken) =>
        CheckCoreAsync(explicitCheck: true, cancellationToken);

    [RelayCommand]
    private void ToggleDetails() => IsDetailsExpanded = !IsDetailsExpanded;

    [RelayCommand]
    private void ShowBanner()
    {
        if (AvailableRelease is not null)
        {
            if (Status == VlcUpdateStatus.Unchecked)
            {
                Status = string.IsNullOrWhiteSpace(_verifiedInstallerPath)
                    ? VlcUpdateStatus.NeedUpdate
                    : VlcUpdateStatus.ReadyToInstall;
            }

            IsPaneVisible = true;
        }
    }

    [RelayCommand]
    private void Dismiss()
    {
        IsDetailsExpanded = false;
        IsPaneVisible = false;
        // Preserve AvailableRelease so the Menu Bar "⬆ Update X.Y.Z" badge remains clickable.
        if (Status is not (VlcUpdateStatus.Downloading or VlcUpdateStatus.ReadyToInstall))
        {
            Status = VlcUpdateStatus.Unchecked;
        }
    }

    [RelayCommand]
    private void CancelDownload() => _downloadCts?.Cancel();

    [RelayCommand]
    private async Task DownloadAsync(CancellationToken cancellationToken)
    {
        if (_updateEngine is null || AvailableRelease is null || Status == VlcUpdateStatus.Downloading)
        {
            return;
        }

        var release = AvailableRelease;
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _downloadCts = linked;

        RunOnUi(() =>
        {
            ErrorMessage = string.Empty;
            ProgressFraction = 0.0;
            ProgressText = $"Downloading Frog Player {release.FormattedVersion}...";
            Status = VlcUpdateStatus.Downloading;
            IsPaneVisible = true;
        });

        var progress = new Progress<VlcUpdateDownloadProgress>(p =>
        {
            var speedMb = p.BytesPerSecond / (1024d * 1024d);
            var downloadedMb = p.DownloadedBytes / (1024d * 1024d);
            var totalText = p.TotalBytes > 0 ? $" / {p.TotalBytes / (1024d * 1024d):0.1} MB" : string.Empty;
            var etaText = p.EstimatedRemaining.HasValue ? $" · {p.EstimatedRemaining.Value:mm\\:ss} left" : string.Empty;
            RunOnUi(() =>
            {
                ProgressFraction = p.Fraction;
                ProgressText = $"Downloading {downloadedMb:0.1}{totalText} ({p.Fraction * 100:0.0}% · {speedMb:0.1} MB/s{etaText})";
                OnPropertyChanged(nameof(HeadlineText));
            });
        });

        var result = await _updateEngine
            .DownloadAndVerifyAsync(release, destinationDirectory: null, progress, linked.Token)
            .ConfigureAwait(false);

        if (ReferenceEquals(_downloadCts, linked))
        {
            _downloadCts.Dispose();
            _downloadCts = null;
        }

        RunOnUi(() =>
        {
            if (result.Succeeded && !string.IsNullOrWhiteSpace(result.InstallerPath))
            {
                _verifiedInstallerPath = result.InstallerPath;
                ProgressFraction = 1.0;
                ProgressText = string.Empty;
                ErrorMessage = string.Empty;
                Status = VlcUpdateStatus.ReadyToInstall;
                IsPaneVisible = true;
            }
            else if (linked.IsCancellationRequested)
            {
                ProgressFraction = 0.0;
                ProgressText = string.Empty;
                ErrorMessage = string.Empty;
                Status = VlcUpdateStatus.NeedUpdate;
            }
            else
            {
                ProgressFraction = 0.0;
                ProgressText = string.Empty;
                ErrorMessage = result.ErrorMessage ?? "Download failed.";
                Status = VlcUpdateStatus.CheckFailed;
                IsPaneVisible = true;
            }
        });
    }

    [RelayCommand]
    private void InstallAndClose()
    {
        if (_updateEngine is null || string.IsNullOrWhiteSpace(_verifiedInstallerPath))
        {
            return;
        }

        if (_updateEngine.LaunchInstaller(_verifiedInstallerPath, out var error))
        {
            RunOnUi(() => CloseRequested?.Invoke(this, EventArgs.Empty));
        }
        else
        {
            RunOnUi(() =>
            {
                ErrorMessage = error ?? "Could not launch installer.";
                Status = VlcUpdateStatus.InstallFailed;
                IsPaneVisible = true;
            });
        }
    }

    private async Task CheckCoreAsync(bool explicitCheck, CancellationToken cancellationToken)
    {
        if (Status == VlcUpdateStatus.Checking)
        {
            return;
        }

        if (_updateEngine is null)
        {
            RunOnUi(() =>
            {
                ExplicitCheck = explicitCheck;
                ErrorMessage = "Update service is unavailable.";
                Status = VlcUpdateStatus.CheckFailed;
                IsPaneVisible = explicitCheck;
            });
            return;
        }

        if (_updateEngine.IsPackagedStoreBuild)
        {
            RunOnUi(() =>
            {
                ExplicitCheck = explicitCheck;
                AvailableRelease = null;
                Description = "This copy was installed from Microsoft Store and updates automatically through the Store.";
                ErrorMessage = string.Empty;
                Status = VlcUpdateStatus.UpToDate;
                IsPaneVisible = explicitCheck;
            });
            return;
        }

        RunOnUi(() =>
        {
            ExplicitCheck = explicitCheck;
            IsDetailsExpanded = false;
            ErrorMessage = string.Empty;
            AvailableRelease = null;
            Description = string.Empty;
            _verifiedInstallerPath = null;
            Status = VlcUpdateStatus.Checking;
            if (explicitCheck)
            {
                IsPaneVisible = true;
            }
        });

        var result = await _updateEngine.CheckAsync(_settings.UpdateStatusUrl, cancellationToken).ConfigureAwait(false);
        await _settings.RecordUpdateCheckTimestampAsync(DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        RunOnUi(() =>
        {
            if (!result.Succeeded || result.Release is null)
            {
                ErrorMessage = result.ErrorMessage ?? "Unknown update error.";
                Status = VlcUpdateStatus.CheckFailed;
                IsPaneVisible = explicitCheck;
                return;
            }

            var release = result.Release;
            if (_updateEngine.NeedUpgrade(_installedVersion, release))
            {
                AvailableRelease = release;
                LatestVersionText = release.FormattedVersion;
                Description = release.Description;
                OnPropertyChanged(nameof(HasSecurityNotice));
                Status = VlcUpdateStatus.NeedUpdate;
                IsPaneVisible = true;
            }
            else
            {
                AvailableRelease = null;
                LatestVersionText = InstalledVersionText;
                Description = string.Empty;
                OnPropertyChanged(nameof(HasSecurityNotice));
                Status = VlcUpdateStatus.UpToDate;
                IsPaneVisible = explicitCheck;
            }
        });
    }

    private void RunOnUi(Action action)
    {
        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = null;
    }
}
