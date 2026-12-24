using System.Windows;
using FrogPlayer.App.DependencyInjection;
using FrogPlayer.App.Interop;
using FrogPlayer.Infrastructure.Diagnostics;
using FrogPlayer.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace FrogPlayer.App;

public sealed partial class App : Application, IAsyncDisposable
{
    private ServiceProvider? _services;
    private SingleInstanceCoordinator? _singleInstance;
    private CrashDiagnosticsService? _diagnostics;
    private CancellationTokenSource? _startupUpdateCts;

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

            // VLC-style off-critical-path background update check honoring qt-updates-notif & interval days.
            if (vm.Update.ShouldRunScheduledAutoCheck(DateTimeOffset.UtcNow))
            {
                _startupUpdateCts = new CancellationTokenSource();
                _ = RunScheduledUpdateCheckAsync(vm.Update, _startupUpdateCts.Token);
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

    private static async Task RunScheduledUpdateCheckAsync(UpdateViewModel updateVm, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
            await updateVm.CheckForUpdatesAsync(explicitCheck: false, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // App closed before scheduled background check started.
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await DisposeAsync().ConfigureAwait(true);
        base.OnExit(e);
    }

    public async ValueTask DisposeAsync()
    {
        WindowsSystemInterop.SetPlaybackSleepPrevention(false);
        if (_startupUpdateCts is not null)
        {
            await _startupUpdateCts.CancelAsync().ConfigureAwait(true);
            _startupUpdateCts.Dispose();
            _startupUpdateCts = null;
        }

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
