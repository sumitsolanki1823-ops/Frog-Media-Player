using System.Windows;
using FrogPlayer.App.DependencyInjection;
using FrogPlayer.App.Interop;
using FrogPlayer.App.Dialogs;
using FrogPlayer.Infrastructure.Diagnostics;
using FrogPlayer.Infrastructure.Updates;
using FrogPlayer.Settings;
using FrogPlayer.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Windows.Threading;

namespace FrogPlayer.App;

public sealed partial class App : Application, IAsyncDisposable
{
    private ServiceProvider? _services;
    private SingleInstanceCoordinator? _singleInstance;
    private CrashDiagnosticsService? _diagnostics;
    private DispatcherTimer? _updateCheckTimer;
    private string? _lastUpdateNotificationVersion;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var allowMultiple = e.Args.Any(static a =>
            string.Equals(a, "--new-instance", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "--no-one-instance", StringComparison.OrdinalIgnoreCase));
        var forwardArgs = e.Args
            .Where(static a =>
                !string.Equals(a, "--new-instance", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(a, "--no-one-instance", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (!allowMultiple)
        {
            _singleInstance = new SingleInstanceCoordinator();
            if (!_singleInstance.IsPrimaryInstance)
            {
                await SingleInstanceCoordinator.ForwardArgumentsToPrimaryAsync(forwardArgs).ConfigureAwait(true);
                Shutdown();
                return;
            }
        }

        try
        {
            var collection = new ServiceCollection();
            collection.AddFrogPlayerServices();
            _services = collection.BuildServiceProvider();
            _diagnostics = _services.GetRequiredService<CrashDiagnosticsService>();

            DispatcherUnhandledException += async (_, args) =>
            {
                if (_diagnostics is not null)
                {
                    await _diagnostics.WriteCrashReportAsync("Dispatcher", args.Exception).ConfigureAwait(false);
                }
            };

            var vm = _services.GetRequiredService<MainPlayerViewModel>();
            await vm.Settings.LoadAsync().ConfigureAwait(true);
            vm.SyncAfterSettingsLoaded();
            await vm.Library.InitializeAndRefreshAsync().ConfigureAwait(true);

            var mainWindow = _services.GetRequiredService<MainWindow>();
            mainWindow.Show();
            mainWindow.CheckForUpdatesCallback = () => CheckForUpdatesAsync(mainWindow);
            if (vm.Settings.AutomaticallyCheckForUpdates)
            {
                _ = CheckForUpdatesAsync(mainWindow);
                _updateCheckTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromHours(6),
                };
                _updateCheckTimer.Tick += async (_, _) => await CheckForUpdatesAsync(mainWindow).ConfigureAwait(true);
                _updateCheckTimer.Start();
            }

            _singleInstance?.StartListening(args =>
                Dispatcher.InvokeAsync(async () =>
                {
                    mainWindow.Activate();
                    await vm.HandleDroppedPathsAsync(args).ConfigureAwait(true);
                }).Task);

            if (forwardArgs.Length > 0)
            {
                await vm.HandleDroppedPathsAsync(forwardArgs).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Frog Player failed to start:\n{ex.Message}", "Frog Player Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task CheckForUpdatesAsync(MainWindow owner)
    {
        if (_services is null)
        {
            return;
        }

        try
        {
            var settingsStore = _services.GetRequiredService<ISettingsStore>();
            var settings = await settingsStore.LoadAsync().ConfigureAwait(true);
            var manifestUrl = settings.CheckForBetaUpdates
                ? settings.UpdateBetaManifestUrl ?? settings.UpdateManifestUrl
                : settings.UpdateManifestUrl;

            var updateService = _services.GetRequiredService<UpdateService>();
            var assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0);
            var availability = await updateService.CheckAsync(
                manifestUrl,
                assemblyVersion,
                settings.DismissedUpdateVersion,
                CancellationToken.None).ConfigureAwait(true);

            if (availability is null ||
                string.Equals(_lastUpdateNotificationVersion, availability.Manifest.LatestVersion, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastUpdateNotificationVersion = availability.Manifest.LatestVersion;
            var dialog = new UpdateDialog(
                updateService,
                availability,
                dismissedVersion => _ = DismissUpdateAsync(settingsStore, dismissedVersion),
                settings.NotifyBeforeInstalling);
            dialog.Owner = owner;
            dialog.Show();

            if (settings.AutomaticallyDownloadUpdates)
            {
                dialog.StartDownload();
            }
        }
        catch (Exception ex)
        {
            if (_diagnostics is not null)
            {
                _ = _diagnostics.WriteCrashReportAsync("UpdateCheck", ex);
            }
        }
    }

    private static async Task DismissUpdateAsync(ISettingsStore settingsStore, string dismissedVersion)
    {
        var latestSettings = await settingsStore.LoadAsync().ConfigureAwait(true);
        await settingsStore.SaveAsync(
            latestSettings with { DismissedUpdateVersion = dismissedVersion }).ConfigureAwait(true);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await DisposeAsync().ConfigureAwait(true);
        base.OnExit(e);
    }

    public async ValueTask DisposeAsync()
    {
        WindowsSystemInterop.SetPlaybackSleepPrevention(false);
        _updateCheckTimer?.Stop();
        _updateCheckTimer = null;

        if (_singleInstance is not null)
        {
            await _singleInstance.DisposeAsync().ConfigureAwait(true);
            _singleInstance = null;
        }

        if (_services is not null)
        {
            await _services.DisposeAsync().ConfigureAwait(true);
            _services = null;
        }
    }
}
