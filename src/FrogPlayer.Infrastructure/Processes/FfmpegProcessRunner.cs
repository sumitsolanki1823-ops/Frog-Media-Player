using System.Collections.Concurrent;
using System.Diagnostics;
using FrogPlayer.Core.Results;

namespace FrogPlayer.Infrastructure.Processes;

public sealed record ProcessExecutionResult(int ExitCode, string StandardOutput, string StandardError);

public interface IFfmpegProcessRunner
{
    Task<Result<ProcessExecutionResult, MediaError>> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);
}

public interface IInteractiveFfmpegProcess : IAsyncDisposable
{
    bool HasExited { get; }
    int ExitCode { get; }
    string StandardError { get; }
    Task SendQuitAsync(CancellationToken cancellationToken = default);
    Task<int> WaitForExitAsync(CancellationToken cancellationToken = default);
}

public interface IInteractiveFfmpegRunner
{
    Result<IInteractiveFfmpegProcess, MediaError> StartInteractive(
        string executablePath,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null);
}

public static class FfmpegExecutableLocator
{
    private static readonly ConcurrentDictionary<string, string> ResolvedCache = new(StringComparer.OrdinalIgnoreCase);

    public static string Resolve(string executableNameOrPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executableNameOrPath);
        if (Path.IsPathRooted(executableNameOrPath) || executableNameOrPath.Contains(Path.DirectorySeparatorChar))
        {
            return executableNameOrPath;
        }

        return ResolvedCache.GetOrAdd(executableNameOrPath, LocateCore);
    }

    private static string LocateCore(string toolName)
    {
        var exeName = toolName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? toolName
            : toolName + ".exe";

        var baseTools = Path.Combine(AppContext.BaseDirectory, "tools", exeName);
        if (File.Exists(baseTools))
        {
            return baseTools;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        var winGetRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WinGet",
            "Packages");

        if (Directory.Exists(winGetRoot))
        {
            var match = Directory.EnumerateFiles(winGetRoot, exeName, SearchOption.AllDirectories).FirstOrDefault();
            if (!string.IsNullOrEmpty(match))
            {
                return match;
            }
        }

        return toolName;
    }
}

public sealed class SystemFfmpegProcessRunner : IFfmpegProcessRunner, IInteractiveFfmpegRunner
{
    public async Task<Result<ProcessExecutionResult, MediaError>> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfoResult = BuildStartInfo(executablePath, arguments, redirectStandardInput: false);
        if (startInfoResult.IsFailure)
        {
            return Result.Failure<ProcessExecutionResult, MediaError>(startInfoResult.Error);
        }

        using var process = new Process { StartInfo = startInfoResult.Value };
        var stdout = new System.Text.StringBuilder();
        var stderr = new System.Text.StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                stdout.AppendLine(e.Data);
                onProgressLine?.Invoke(e.Data);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                stderr.AppendLine(e.Data);
            }
        };

        try
        {
            if (!process.Start())
            {
                return Result.Failure<ProcessExecutionResult, MediaError>(
                    new MediaError(MediaErrorCode.ProcessFailed, $"Failed to start '{startInfoResult.Value.FileName}'."));
            }
        }
        catch (Exception ex)
        {
            return Result.Failure<ProcessExecutionResult, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"Failed to launch '{startInfoResult.Value.FileName}': {ex.Message}"));
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // Process exited concurrently.
            }

            return Result.Failure<ProcessExecutionResult, MediaError>(
                new MediaError(MediaErrorCode.Cancelled, "Process execution cancelled."));
        }

        return Result.Success<ProcessExecutionResult, MediaError>(
            new ProcessExecutionResult(process.ExitCode, stdout.ToString(), stderr.ToString()));
    }

    public Result<IInteractiveFfmpegProcess, MediaError> StartInteractive(
        string executablePath,
        IReadOnlyList<string> arguments,
        Action<string>? onOutputLine = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfoResult = BuildStartInfo(executablePath, arguments, redirectStandardInput: true);
        if (startInfoResult.IsFailure)
        {
            return Result.Failure<IInteractiveFfmpegProcess, MediaError>(startInfoResult.Error);
        }

        var process = new Process { StartInfo = startInfoResult.Value };
        var stderr = new System.Text.StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onOutputLine?.Invoke(e.Data);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (stderr)
                {
                    stderr.AppendLine(e.Data);
                }

                onOutputLine?.Invoke(e.Data);
            }
        };

        try
        {
            if (!process.Start())
            {
                process.Dispose();
                return Result.Failure<IInteractiveFfmpegProcess, MediaError>(
                    new MediaError(MediaErrorCode.ProcessFailed, $"Failed to start '{startInfoResult.Value.FileName}'."));
            }
        }
        catch (Exception ex)
        {
            process.Dispose();
            return Result.Failure<IInteractiveFfmpegProcess, MediaError>(
                new MediaError(MediaErrorCode.ProcessFailed, $"Failed to launch '{startInfoResult.Value.FileName}': {ex.Message}"));
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        return Result.Success<IInteractiveFfmpegProcess, MediaError>(
            new InteractiveFfmpegProcess(process, stderr));
    }

    private static Result<ProcessStartInfo, MediaError> BuildStartInfo(
        string executablePath,
        IReadOnlyList<string> arguments,
        bool redirectStandardInput)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = FfmpegExecutableLocator.Resolve(executablePath),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = redirectStandardInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var arg in arguments)
        {
            if (arg.Contains('\0', StringComparison.Ordinal))
            {
                return Result.Failure<ProcessStartInfo, MediaError>(
                    new MediaError(MediaErrorCode.SecurityViolation, "Argument contains null byte."));
            }

            startInfo.ArgumentList.Add(arg);
        }

        return Result.Success<ProcessStartInfo, MediaError>(startInfo);
    }

    private sealed class InteractiveFfmpegProcess(Process process, System.Text.StringBuilder stderr) : IInteractiveFfmpegProcess
    {
        public bool HasExited => process.HasExited;
        public int ExitCode => process.ExitCode;

        public string StandardError
        {
            get
            {
                lock (stderr)
                {
                    return stderr.ToString();
                }
            }
        }

        public async Task SendQuitAsync(CancellationToken cancellationToken = default)
        {
            if (process.HasExited)
            {
                return;
            }

            try
            {
                await process.StandardInput.WriteLineAsync("q".AsMemory(), cancellationToken).ConfigureAwait(false);
                await process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                // Process exited while sending quit command.
            }
            catch (InvalidOperationException)
            {
                // Input stream already closed.
            }
        }

        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken = default)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!process.HasExited)
                {
                    await SendQuitAsync().ConfigureAwait(false);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
            }
            catch
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}

public static class PathSanitizer
{
    public static Result<string, MediaError> ResolveInsideRoot(string rootDirectory, string relativeOrUntrustedPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOrUntrustedPath);

        if (relativeOrUntrustedPath.Contains('\0', StringComparison.Ordinal))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.SecurityViolation, "Path contains null bytes."));
        }

        var fullRoot = Path.GetFullPath(rootDirectory);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        var combined = Path.GetFullPath(Path.Combine(fullRoot, relativeOrUntrustedPath));
        if (!combined.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<string, MediaError>(
                new MediaError(MediaErrorCode.SecurityViolation, "Path escapes allowed root directory."));
        }

        return Result.Success<string, MediaError>(combined);
    }
}
