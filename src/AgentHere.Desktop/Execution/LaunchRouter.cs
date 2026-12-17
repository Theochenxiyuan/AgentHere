using System.IO;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.Execution;

internal sealed class LaunchRouter : IDisposable
{
    private readonly TerminalLauncher _terminalLauncher;
    private readonly HerdrTerminalLauncher _herdrTerminalLauncher;
    private readonly KeroTerminalLauncher _keroTerminalLauncher;
    private readonly TernTerminalLauncher _ternTerminalLauncher;
    private readonly OpenCodeDesktopLauncher _openCodeDesktopLauncher;
    private readonly OpenChamberDesktopLauncher _openChamberDesktopLauncher;
    private readonly DesktopDeepLinkLauncher _desktopDeepLinkLauncher;
    private readonly TargetCommandBuilder _commandBuilder;
    private readonly InlinePrintRunner _inlinePrintRunner;

    public LaunchRouter(
        TerminalLauncher terminalLauncher,
        HerdrTerminalLauncher herdrTerminalLauncher,
        KeroTerminalLauncher keroTerminalLauncher,
        TernTerminalLauncher ternTerminalLauncher,
        OpenCodeDesktopLauncher openCodeDesktopLauncher,
        OpenChamberDesktopLauncher openChamberDesktopLauncher,
        DesktopDeepLinkLauncher desktopDeepLinkLauncher,
        WindowsCommandShimResolver? shimResolver = null,
        InlinePrintRunner? inlinePrintRunner = null)
    {
        _terminalLauncher = terminalLauncher;
        _herdrTerminalLauncher = herdrTerminalLauncher;
        _keroTerminalLauncher = keroTerminalLauncher;
        _ternTerminalLauncher = ternTerminalLauncher;
        _openCodeDesktopLauncher = openCodeDesktopLauncher;
        _openChamberDesktopLauncher = openChamberDesktopLauncher;
        _desktopDeepLinkLauncher = desktopDeepLinkLauncher;
        _commandBuilder = new TargetCommandBuilder(shimResolver ?? new WindowsCommandShimResolver());
        _inlinePrintRunner = inlinePrintRunner ?? new InlinePrintRunner();
    }

    public event Action<bool>? ClipboardCopyCompleted;

    public async Task<PromptLaunchResult> LaunchAsync(
        TargetProfile target,
        InvocationPayload payload,
        LauncherConfigSnapshot config,
        string? effectiveLanguage)
    {
        var clipboardPlan = OpenClipboardPolicy.Prepare(target, payload, config.Templates);
        var effectivePayload = clipboardPlan.EffectivePayload;

        if (clipboardPlan.ShouldCopyToClipboard)
        {
            var copied = ClipboardTextWriter.TrySetText(clipboardPlan.ClipboardText!);
            ClipboardCopyCompleted?.Invoke(copied);
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(effectivePayload.Cwd) && Directory.Exists(effectivePayload.Cwd))
            {
                RecentDirectoryStore.Record(effectivePayload.Cwd);
            }

            if (string.Equals(target.Transport, TargetTransports.OpenCodeDesktop, StringComparison.OrdinalIgnoreCase))
            {
                return await _openCodeDesktopLauncher.LaunchAsync(target, effectivePayload, config.Templates);
            }

            if (string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase))
            {
                await _openChamberDesktopLauncher.LaunchAsync(target, effectivePayload, config.Templates);
                return PromptLaunchResult.Succeeded;
            }

            if (string.Equals(target.Transport, TargetTransports.DesktopDeepLink, StringComparison.OrdinalIgnoreCase))
            {
                _desktopDeepLinkLauncher.Launch(target, effectivePayload, config.Templates);
                return PromptLaunchResult.Succeeded;
            }

            if (string.Equals(
                    TerminalHostModes.Normalize(config.Settings.TerminalHostMode),
                    TerminalHostModes.AgentEnvironment,
                    StringComparison.OrdinalIgnoreCase))
            {
                var agentEnv = AgentTerminalEnvironments.Normalize(config.Settings.AgentTerminalEnvironment);
                if (string.Equals(agentEnv, AgentTerminalEnvironments.Kero, StringComparison.OrdinalIgnoreCase))
                {
                    await _keroTerminalLauncher.LaunchAsync(
                        target,
                        effectivePayload,
                        config.Templates,
                        config.Settings,
                        effectiveLanguage);
                    return PromptLaunchResult.Succeeded;
                }

                if (string.Equals(agentEnv, AgentTerminalEnvironments.Tern, StringComparison.OrdinalIgnoreCase))
                {
                    await _ternTerminalLauncher.LaunchAsync(
                        target,
                        effectivePayload,
                        config.Templates,
                        config.Settings,
                        effectiveLanguage);
                    return PromptLaunchResult.Succeeded;
                }

                await _herdrTerminalLauncher.LaunchAsync(
                    target,
                    effectivePayload,
                    config.Templates,
                    config.Settings,
                    effectiveLanguage);
                return PromptLaunchResult.Succeeded;
            }

            _terminalLauncher.Launch(
                target,
                effectivePayload,
                config.Templates,
                config.Settings,
                effectiveLanguage);
            return PromptLaunchResult.Succeeded;
        }
        catch (Exception exception)
        {
            AppLogStore.AppendTimestampedError("launch-errors.log", target.Id, exception);
            throw;
        }
    }

    /// <summary>Runs a one-shot terminal CLI mode without a terminal window and returns its captured output.</summary>
    public async Task<InlinePrintResult> RunInlineAsync(
        TargetProfile target,
        InvocationPayload payload,
        LauncherConfigSnapshot config,
        string? effectiveLanguage,
        IProgress<InlinePrintSnapshot>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(payload.Cwd) && Directory.Exists(payload.Cwd))
            {
                RecentDirectoryStore.Record(payload.Cwd);
            }

            var executionPayload = _commandBuilder.Build(
                target,
                payload,
                config.Templates,
                config.Settings.NonInteractiveExitBehavior,
                effectiveLanguage);
            return await _inlinePrintRunner.RunAsync(executionPayload, progress, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            AppLogStore.AppendTimestampedError("launch-errors.log", target.Id, exception);
            throw;
        }
    }

    public void Dispose()
    {
        _openCodeDesktopLauncher.Dispose();
        _openChamberDesktopLauncher.Dispose();
    }
}
