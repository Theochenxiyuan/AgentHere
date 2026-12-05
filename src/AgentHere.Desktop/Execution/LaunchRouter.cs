using System.IO;
using System.Runtime.InteropServices;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.Execution;

internal sealed class LaunchRouter : IDisposable
{
    private readonly TerminalLauncher _terminalLauncher;
    private readonly HerdrTerminalLauncher _herdrTerminalLauncher;
    private readonly KeroTerminalLauncher _keroTerminalLauncher;
    private readonly OpenCodeDesktopLauncher _openCodeDesktopLauncher;
    private readonly OpenChamberDesktopLauncher _openChamberDesktopLauncher;
    private readonly DesktopDeepLinkLauncher _desktopDeepLinkLauncher;

    public LaunchRouter(
        TerminalLauncher terminalLauncher,
        HerdrTerminalLauncher herdrTerminalLauncher,
        KeroTerminalLauncher keroTerminalLauncher,
        OpenCodeDesktopLauncher openCodeDesktopLauncher,
        OpenChamberDesktopLauncher openChamberDesktopLauncher,
        DesktopDeepLinkLauncher desktopDeepLinkLauncher)
    {
        _terminalLauncher = terminalLauncher;
        _herdrTerminalLauncher = herdrTerminalLauncher;
        _keroTerminalLauncher = keroTerminalLauncher;
        _openCodeDesktopLauncher = openCodeDesktopLauncher;
        _openChamberDesktopLauncher = openChamberDesktopLauncher;
        _desktopDeepLinkLauncher = desktopDeepLinkLauncher;
    }

    public event Action<bool>? ClipboardCopyCompleted;

    public async Task LaunchAsync(
        TargetProfile target,
        InvocationPayload payload,
        LauncherConfigSnapshot config,
        string? effectiveLanguage)
    {
        var clipboardPlan = OpenClipboardPolicy.Prepare(target, payload, config.Templates);
        var effectivePayload = clipboardPlan.EffectivePayload;

        if (clipboardPlan.ShouldCopyToClipboard)
        {
            var copied = TryCopyTextToClipboard(clipboardPlan.ClipboardText!);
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
                await _openCodeDesktopLauncher.LaunchAsync(target, effectivePayload, config.Templates);
                return;
            }

            if (string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase))
            {
                await _openChamberDesktopLauncher.LaunchAsync(target, effectivePayload, config.Templates);
                return;
            }

            if (string.Equals(target.Transport, TargetTransports.DesktopDeepLink, StringComparison.OrdinalIgnoreCase))
            {
                _desktopDeepLinkLauncher.Launch(target, effectivePayload, config.Templates);
                return;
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
                    return;
                }

                await _herdrTerminalLauncher.LaunchAsync(
                    target,
                    effectivePayload,
                    config.Templates,
                    config.Settings,
                    effectiveLanguage);
                return;
            }

            _terminalLauncher.Launch(
                target,
                effectivePayload,
                config.Templates,
                config.Settings,
                effectiveLanguage);
        }
        catch (Exception exception)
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

    private static bool TryCopyTextToClipboard(string text)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(20);
            }
            catch (ExternalException)
            {
                return false;
            }
        }

        return false;
    }
}
