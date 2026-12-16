using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FrogPlayer.App.Interop;

internal static partial class WindowsSystemInterop
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtMainWindow = 2;

    [Flags]
    private enum ExecutionState : uint
    {
        EsContinuous = 0x80000000,
        EsDisplayRequired = 0x00000002,
        EsSystemRequired = 0x00000001,
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(ExecutionState esFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint lpPoint);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    public static bool TryGetCursorPosition(out int x, out int y)
    {
        if (GetCursorPos(out var pt))
        {
            x = pt.X;
            y = pt.Y;
            return true;
        }

        x = 0;
        y = 0;
        return false;
    }

    public static bool IsWindowOrOwnedActive(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero)
        {
            return false;
        }

        if (new WindowInteropHelper(window).Handle == fg)
        {
            return true;
        }

        foreach (Window owned in window.OwnedWindows)
        {
            if (new WindowInteropHelper(owned).Handle == fg)
            {
                return true;
            }
        }

        return false;
    }

    public static void ApplyMicaAndDarkTitleBar(Window window, bool useDarkMode)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int dark = useDarkMode ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            int mica = DwmsbtMainWindow;
            _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref mica, sizeof(int));
        }
    }

    public static void SetPlaybackSleepPrevention(bool preventSleep)
    {
        var flags = preventSleep
            ? ExecutionState.EsContinuous | ExecutionState.EsDisplayRequired | ExecutionState.EsSystemRequired
            : ExecutionState.EsContinuous;
        _ = SetThreadExecutionState(flags);
    }
}

public sealed class SingleInstanceCoordinator : IAsyncDisposable
{
    private const string MutexName = @"Local\FrogPlayer.SingleInstance.Mutex";
    private const string PipeName = "FrogPlayer.SingleInstance.Pipe";

    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenTask;

    public bool IsPrimaryInstance { get; }

    public SingleInstanceCoordinator()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        IsPrimaryInstance = createdNew;
    }

    public void StartListening(Func<string[], Task> onArgumentsReceived)
    {
        ArgumentNullException.ThrowIfNull(onArgumentsReceived);
        if (!IsPrimaryInstance)
        {
            return;
        }

        _listenTask = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                    using var reader = new StreamReader(server);
                    var payload = await reader.ReadToEndAsync(_cts.Token).ConfigureAwait(false);
                    var args = payload.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (args.Length > 0)
                    {
                        await onArgumentsReceived(args).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (IOException)
                {
                    // Continue listening on transient pipe errors.
                }
            }
        });
    }

    public static async Task ForwardArgumentsToPrimaryAsync(string[] args, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0)
        {
            return;
        }

        try
        {
            await using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(1500, cancellationToken).ConfigureAwait(false);
            await using var writer = new StreamWriter(client);
            await writer.WriteAsync(string.Join('\n', args)).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Primary instance did not respond within timeout.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_listenTask is not null)
        {
            try
            {
                await _listenTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        if (IsPrimaryInstance)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
        _cts.Dispose();
    }
}
