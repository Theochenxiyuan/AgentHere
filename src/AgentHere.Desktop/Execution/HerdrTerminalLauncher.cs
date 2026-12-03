using System.Diagnostics;
using System.IO;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed class HerdrTerminalLauncher
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupPollTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupPollInterval = TimeSpan.FromMilliseconds(250);

    private readonly TerminalHostProber _hostProber;
    private readonly TargetCommandBuilder _commandBuilder;

    public HerdrTerminalLauncher(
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
        var herdrOverride = settings.GetTerminalPathOverride(AgentTerminalEnvironments.Herdr);
        var probe = _hostProber.LocateHerdrApp(herdrOverride);
        if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            var message = probe.HasOverride
                ? Loc.Format("Str_Terminal_Err_HerdrOverrideNotFound", herdrOverride ?? string.Empty)
                : Loc.Get("Str_Terminal_Err_HerdrNotDetected");
            throw new InvalidOperationException(message);
        }

        var herdrExe = probe.LocatedPath;
        var executionPayload = _commandBuilder.Build(
            target,
            invocation,
            templates,
            NonInteractiveExitBehaviors.AutoClose,
            language);

        var lsJson = await EnsureHerdrReadyAndListAsync(herdrExe, cancellationToken);
        var matchingSpaceId = HerdrCommandBuilder.FindMatchingSpaceId(lsJson, executionPayload.Cwd);
        var hasAnyLocalSpace = HerdrCommandBuilder.HasAnyLocalSpace(lsJson);

        var command = HerdrCommandBuilder.BuildLaunchCommand(
            executionPayload,
            settings.HerdrOpenBehavior,
            matchingSpaceId,
            hasAnyLocalSpace);

        var result = await RunHerdrCliAsync(
            herdrExe,
            ["do", command.CommandName, command.JsonArguments],
            CommandTimeout,
            cancellationToken);

        if (result.ExitCode != 0)
        {
            var detail = HerdrCommandBuilder.TryExtractErrorMessage(result.StandardOutput)
                ?? HerdrCommandBuilder.TryExtractErrorMessage(result.StandardError)
                ?? $"exit code {result.ExitCode}";
            throw new InvalidOperationException(Loc.Format("Str_Terminal_Err_HerdrCommandFailed", detail));
        }

        TryRaiseHerdrWindow(herdrExe);
    }

    private static async Task<string?> EnsureHerdrReadyAndListAsync(
        string herdrExe,
        CancellationToken cancellationToken)
    {
        var initialLs = await RunHerdrCliAsync(herdrExe, ["ls"], TimeSpan.FromSeconds(3), cancellationToken);
        if (initialLs.ExitCode == 0 && !string.IsNullOrWhiteSpace(initialLs.StandardOutput))
        {
            return initialLs.StandardOutput;
        }

        StartHerdrAppWindow(herdrExe);

        var deadline = DateTime.UtcNow + StartupPollTimeout;
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(StartupPollInterval, cancellationToken);

            var status = await RunHerdrCliAsync(herdrExe, ["status"], TimeSpan.FromSeconds(2), cancellationToken);
            if (status.ExitCode == 0)
            {
                var ls = await RunHerdrCliAsync(herdrExe, ["ls"], TimeSpan.FromSeconds(3), cancellationToken);
                return ls.ExitCode == 0 ? ls.StandardOutput : null;
            }
        }

        throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_HerdrStartTimeout"));
    }

    private static void StartHerdrAppWindow(string herdrExe)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = herdrExe,
            WorkingDirectory = Path.GetDirectoryName(herdrExe)
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
        };

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            throw new InvalidOperationException(Loc.Get("Str_Terminal_Err_HerdrCannotStart"));
        }
    }

    private static void TryRaiseHerdrWindow(string herdrExe)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = herdrExe,
                WorkingDirectory = Path.GetDirectoryName(herdrExe)
                    ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = false,
            };
            using var _ = Process.Start(startInfo);
        }
        catch
        {
        }
    }

    private static async Task<CliRunResult> RunHerdrCliAsync(
        string herdrExe,
        IReadOnlyList<string> args,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = herdrExe,
            WorkingDirectory = Path.GetDirectoryName(herdrExe)
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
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

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return new CliRunResult(-1, string.Empty, $"Unable to start '{herdrExe}'.");
        }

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
            return new CliRunResult(-1, string.Empty, "Timed out waiting for herdr-app.");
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

    private sealed record CliRunResult(int ExitCode, string StandardOutput, string StandardError);
}
