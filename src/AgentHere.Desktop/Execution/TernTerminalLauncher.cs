using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed partial class TernTerminalLauncher
{
    private const int AsfwAny = -1;

    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ShortCommandTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WindowWaitTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan WindowPollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan StaleScriptAge = TimeSpan.FromHours(6);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly TerminalHostProber _hostProber;
    private readonly TargetCommandBuilder _commandBuilder;

    public TernTerminalLauncher(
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
        var ternOverride = settings.GetTerminalPathOverride(AgentTerminalEnvironments.Tern);
        var probe = _hostProber.LocateTernApp(ternOverride);
        if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            var message = probe.HasOverride
                ? Loc.Format("Str_Terminal_Err_TernOverrideNotFound", ternOverride ?? string.Empty)
                : Loc.Get("Str_Terminal_Err_TernNotDetected");
            throw new InvalidOperationException(message);
        }

        var ternGui = probe.LocatedPath;
        var ternCli = TerminalHostProber.ResolveTernCliExecutable(ternGui);
        var executionPayload = _commandBuilder.Build(
            target,
            invocation,
            templates,
            NonInteractiveExitBehaviors.AutoClose,
            language);

        var (command, scriptFile) = BuildShellSafeCommand(executionPayload);
        var handedOff = false;
        try
        {
            TryAllowForegroundWindow();
            var result = await RunTernCliAsync(
                ternCli,
                TernCommandBuilder.BuildNewTabArguments(executionPayload.Cwd, command),
                executionPayload.Cwd,
                CommandTimeout,
                cancellationToken);

            if (result.ExitCode == 0)
            {
                handedOff = true;
                var blockId = TernCommandBuilder.TryParseCreatedBlockId(result.StandardOutput);
                await BringToFrontAsync(ternGui, ternCli, blockId, executionPayload.Cwd, cancellationToken);
                return;
            }

            // `new tab` needs a running Tern. When nothing answers at all, start a window that runs the command itself.
            var list = await RunTernCliAsync(
                ternCli,
                TernCommandBuilder.BuildListArguments(),
                executionPayload.Cwd,
                ShortCommandTimeout,
                cancellationToken);
            if (list.ExitCode == 0)
            {
                var detail = TernCommandBuilder.TryExtractErrorMessage(result.StandardError)
                    ?? TernCommandBuilder.TryExtractErrorMessage(result.StandardOutput)
                    ?? $"exit code {result.ExitCode}";
                throw new InvalidOperationException(Loc.Format("Str_Terminal_Err_TernCommandFailed", detail));
            }

            TryAllowForegroundWindow();
            using var started = StartTernGui(ternGui, TernCommandBuilder.BuildWindowLaunchArguments(command), executionPayload.Cwd);
            handedOff = true;
        }
        finally
        {
            // Once a shell has been handed the command, it deletes the script file after reading it.
            if (scriptFile is not null && !handedOff)
            {
                TryDelete(scriptFile);
            }
        }
    }

    private static (IReadOnlyList<string> Command, string? ScriptFile) BuildShellSafeCommand(ExecutionPayload payload)
    {
        var inline = TernCommandBuilder.BuildShellSafeCommand(TernCommandBuilder.BuildLaunchScript(payload));
        if (TernCommandBuilder.FitsInline(inline))
        {
            return (inline, null);
        }

        var directory = Path.Combine(Path.GetTempPath(), "AgentHere", "payloads");
        Directory.CreateDirectory(directory);
        CleanupStaleScripts(directory);

        var scriptFile = Path.Combine(directory, $"tern-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(scriptFile, TernCommandBuilder.BuildInvocation(payload.FileName, payload.Arguments), Utf8NoBom);
        return (TernCommandBuilder.BuildShellSafeCommand(TernCommandBuilder.BuildFileBootstrapScript(scriptFile)), scriptFile);
    }

    private static async Task BringToFrontAsync(
        string ternGui,
        string ternCli,
        string? blockId,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        var processName = Path.GetFileNameWithoutExtension(ternGui);
        var window = TernWindowActivator.FindWindow(processName);
        if (window == IntPtr.Zero)
        {
            // The daemon can run without any window (start at login); open one to show the new tab.
            TryAllowForegroundWindow();
            using var started = StartTernGui(ternGui, [], workingDirectory);
            var deadline = DateTime.UtcNow + WindowWaitTimeout;
            while (window == IntPtr.Zero && DateTime.UtcNow < deadline)
            {
                await Task.Delay(WindowPollInterval, cancellationToken);
                window = TernWindowActivator.FindWindow(processName);
            }
        }

        if (!string.IsNullOrWhiteSpace(blockId))
        {
            _ = await RunTernCliAsync(
                ternCli,
                TernCommandBuilder.BuildFocusArguments(blockId),
                workingDirectory,
                ShortCommandTimeout,
                cancellationToken);
        }

        if (window != IntPtr.Zero)
        {
            TernWindowActivator.Activate(window);
        }
    }

    private static Process StartTernGui(string ternGui, IReadOnlyList<string> args, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ternGui,
            WorkingDirectory = Directory.Exists(workingDirectory)
                ? workingDirectory
                : Path.GetDirectoryName(ternGui) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
        };

        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        try
        {
            return Process.Start(startInfo)
                ?? throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_TernCannotStart"));
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_TernCannotStart"), exception);
        }
    }

    private static async Task<CliRunResult> RunTernCliAsync(
        string ternCli,
        IReadOnlyList<string> args,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var resolvedCwd = Directory.Exists(workingDirectory)
            ? workingDirectory
            : Path.GetDirectoryName(ternCli) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var startInfo = new ProcessStartInfo
        {
            FileName = ternCli,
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
            return new CliRunResult(-1, string.Empty, $"Unable to start '{ternCli}'.");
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
                return new CliRunResult(-1, string.Empty, "Timed out waiting for Tern.");
            }
        }
    }

    private static void CleanupStaleScripts(string directory)
    {
        try
        {
            var cutoff = DateTime.UtcNow - StaleScriptAge;
            foreach (var file in Directory.EnumerateFiles(directory, "tern-*.ps1"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    TryDelete(file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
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
