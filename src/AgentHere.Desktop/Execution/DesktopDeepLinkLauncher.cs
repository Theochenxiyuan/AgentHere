using System.Diagnostics;
using System.IO;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed class DesktopDeepLinkLauncher
{
    private readonly TargetProber _targetProber;

    public DesktopDeepLinkLauncher(TargetProber targetProber)
    {
        _targetProber = targetProber;
    }

    public void Launch(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates)
    {
        var plan = DesktopDeepLinkBuilder.Build(target, invocation, templates);
        var resolvedTarget = ResolveLaunchTarget(target);

        if (resolvedTarget.UseRegisteredProtocol)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = plan.DeepLinkUri,
                UseShellExecute = true,
            };
            using var _ = Process.Start(startInfo);
            return;
        }

        if (string.IsNullOrWhiteSpace(resolvedTarget.ExecutablePath))
        {
            throw new InvalidOperationException(Loc.Format("Str_DesktopDeepLink_Err_NotDetected", target.DisplayName));
        }

        var exeStartInfo = new ProcessStartInfo
        {
            FileName = resolvedTarget.ExecutablePath,
            WorkingDirectory = Directory.Exists(plan.NormalizedDirectory)
                ? plan.NormalizedDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = false,
        };
        exeStartInfo.ArgumentList.Add(plan.DeepLinkUri);

        using var started = Process.Start(exeStartInfo);
        if (started is null)
        {
            throw new InvalidOperationException(Loc.Format("Str_DesktopDeepLink_Err_CannotStart", target.DisplayName));
        }
    }

    private DesktopLaunchTarget ResolveLaunchTarget(TargetProfile target)
    {
        if (target.HasExecutableOverride)
        {
            var probe = _targetProber.Probe(target, target.Executable);
            if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
            {
                throw new FileNotFoundException(
                    Loc.Format("Str_DesktopDeepLink_Err_OverrideNotFound", target.DisplayName, target.Executable),
                    target.Executable);
            }

            return new DesktopLaunchTarget(
                UseRegisteredProtocol: false,
                ExecutablePath: probe.LocatedPath);
        }

        var hasProtocol = _targetProber.HasRegisteredProtocol(target);
        var detectedProbe = _targetProber.Probe(target);
        if (!hasProtocol && (!detectedProbe.Found || string.IsNullOrWhiteSpace(detectedProbe.LocatedPath)))
        {
            throw new FileNotFoundException(
                Loc.Format("Str_DesktopDeepLink_Err_NotDetected", target.DisplayName));
        }

        return new DesktopLaunchTarget(
            UseRegisteredProtocol: hasProtocol,
            ExecutablePath: detectedProbe.LocatedPath);
    }

    private sealed record DesktopLaunchTarget(bool UseRegisteredProtocol, string? ExecutablePath);
}
