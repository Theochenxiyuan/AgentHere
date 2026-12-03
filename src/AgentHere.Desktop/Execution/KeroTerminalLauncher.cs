using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed partial class KeroTerminalLauncher
{
    private const int AsfwAny = -1;

    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FocusTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PostStartFocusTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PostStartFocusPollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan RetryLaunchDelay = TimeSpan.FromMilliseconds(300);

    private readonly TerminalHostProber _hostProber;
    private readonly TargetCommandBuilder _commandBuilder;

    public KeroTerminalLauncher(
        TerminalHostProber hostProber,
        WindowsCommandShimResolver? shimResolver = null)
    {
        _hostProber = hostProber;
        _commandBuilder = new TargetCommandBuilder(shimResolver ?? new WindowsCommandShimResolver());
    }

    public async Task LaunchAsync(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates,
        AppSettings settings,
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var keroOverride = settings.GetTerminalPathOverride(AgentTerminalEnvironments.Kero);
        var probe = _hostProber.LocateKeroApp(keroOverride);
        if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            var message = probe.HasOverride
                ? Loc.Format("Str_Terminal_Err_KeroOverrideNotFound", keroOverride ?? string.Empty)
                : Loc.Get("Str_Terminal_Err_KeroNotDetected");
            throw new InvalidOperationException(message);
        }

        var keroExe = probe.LocatedPath;
        var executionPayload = _commandBuilder.Build(
            target,
            invocation,
            templates,
            NonInteractiveExitBehaviors.AutoClose,
            language);

        TryAllowForegroundWindow();

        var args = KeroCommandBuilder.BuildNewSessionArguments(executionPayload);
        var result = await RunKeroCliAsync(
            keroExe,
            args,
            executionPayload.Cwd,
            CommandTimeout,
            cancellationToken);

        if (result.ExitCode != 0)
        {
            var detail = KeroCommandBuilder.TryExtractErrorMessage(result.StandardError)
                ?? KeroCommandBuilder.TryExtractErrorMessage(result.StandardOutput)
                ?? $"exit code {result.ExitCode}";
            throw new InvalidOperationException(Loc.Format("Str_Terminal_Err_KeroCommandFailed", detail));
        }

        var sessionId = KeroCommandBuilder.TryParseCreatedSessionId(result.StandardOutput);
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            // `kero focus <id>` returns exit code 0 when a Kero GUI app is already
            // connected to kerod (triggering selectSession + showWindow in that
            // existing window). Only launch Kero.exe when no GUI app is open,
            // avoiding duplicate Windows instances caused by single-instance races.
            var focusArgs = KeroCommandBuilder.BuildFocusSessionArguments(sessionId);
            TryAllowForegroundWindow();
            var focusResult = await RunKeroCliAsync(
                keroExe,
                focusArgs,
                executionPayload.Cwd,
                FocusTimeout,
                cancellationToken);

            if (focusResult.ExitCode == 0)
            {
                return;
            }

            await LaunchGuiAndFocusSessionAsync(
                keroExe,
                focusArgs,
                executionPayload.Cwd,
                cancellationToken);
            return;
        }

        using var started = StartKeroGuiProcess(keroExe);
    }

    private static async Task LaunchGuiAndFocusSessionAsync(
        string keroExe,
        IReadOnlyList<string> focusArgs,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        // Try launching the GUI up to twice: if the user just closed Kero, the
        // first launch may hit a dying single-instance socket and exit immediately
        // without opening a window.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            TryAllowForegroundWindow();
            using var guiProcess = StartKeroGuiProcess(keroExe);

            var waitWindow = attempt == 0
                ? PostStartFocusTimeout
                : TimeSpan.FromSeconds(4);
            var deadline = DateTime.UtcNow + waitWindow;

            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(PostStartFocusPollInterval, cancellationToken);

                TryAllowForegroundWindow();
                var focusResult = await RunKeroCliAsync(
                    keroExe,
                    focusArgs,
                    workingDirectory,
                    TimeSpan.FromSeconds(2),
                    cancellationToken);
                if (focusResult.ExitCode == 0)
                {
                    return;
                }

                if (guiProcess.HasExited)
                {
                    break;
                }
            }

            // If the process is still running, let it finish starting up even if
            // kerod focus hasn't completed within the short polling window.
            if (!guiProcess.HasExited)
            {
                return;
            }

            if (attempt == 0)
            {
                await Task.Delay(RetryLaunchDelay, cancellationToken);
            }
        }

        throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_KeroCannotStart"));
    }

    private static Process StartKeroGuiProcess(string keroExe)
    {
        var guiExe = TerminalHostProber.ResolveKeroGuiExecutable(keroExe);
        var isConsoleLinkCopy = IsKeroCliLinkCopy(guiExe);
        var startInfo = new ProcessStartInfo
        {
            FileName = guiExe,
            WorkingDirectory = Path.GetDirectoryName(guiExe)
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = isConsoleLinkCopy,
        };

        try
        {
            var process = Process.Start(startInfo);
            if (process is null)
            {
                throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_KeroCannotStart"));
            }

            return process;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            if (exception is InvalidOperationException)
            {
                throw;
            }

            throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_KeroCannotStart"), exception);
        }
    }

    private static bool IsKeroCliLinkCopy(string executablePath)
    {
        var appDataKeroBin = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "kero",
            "bin");
        var dir = Path.GetDirectoryName(executablePath);
        return !string.IsNullOrWhiteSpace(dir) &&
            string.Equals(
                Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(appDataKeroBin).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<CliRunResult> RunKeroCliAsync(
        string keroExe,
        IReadOnlyList<string> args,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var resolvedCwd = Directory.Exists(workingDirectory)
            ? workingDirectory
            : Path.GetDirectoryName(keroExe) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var startInfo = new ProcessStartInfo
        {
            FileName = keroExe,
            WorkingDirectory = resolvedCwd,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            return new CliRunResult(-1, string.Empty, exception.Message);
        }

        if (process is null)
        {
            return new CliRunResult(-1, string.Empty, $"Unable to start '{keroExe}'.");
        }

        using (process)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            linkedCts.CancelAfter(timeout);

            try
            {
                var stdoutTask = process.StandardOutput.ReadToEndAsync(linkedCts.Token);
                var stderrTask = process.StandardError.ReadToEndAsync(linkedCts.Token);
                await process.WaitForExitAsync(linkedCts.Token);
                var stdout = await stdoutTask;
                var stderr = await stderrTask;
                return new CliRunResult(process.ExitCode, stdout, stderr);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return new CliRunResult(-1, string.Empty, "Timed out waiting for Kero.");
            }
        }
    }

    private static void TryAllowForegroundWindow()
    {
        try
        {
            _ = AllowSetForegroundWindow(AsfwAny);
        }
        catch
        {
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int dwProcessId);

    private sealed record CliRunResult(int ExitCode, string StandardOutput, string StandardError);
}
