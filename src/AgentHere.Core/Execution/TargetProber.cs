using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public interface IProtocolCommandLocator
{
    string? GetProtocolCommand(string scheme);

    bool IsProtocolRegistered(string scheme) => !string.IsNullOrWhiteSpace(GetProtocolCommand(scheme));
}

public sealed class NullProtocolCommandLocator : IProtocolCommandLocator
{
    public static NullProtocolCommandLocator Instance { get; } = new();

    public string? GetProtocolCommand(string scheme) => null;

    public bool IsProtocolRegistered(string scheme) => false;
}

public sealed class TargetProber
{
    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly ICommandEnvironment _env;
    private readonly IProtocolCommandLocator _protocolLocator;

    public TargetProber(
        WindowsCommandShimResolver? shimResolver = null,
        ICommandEnvironment? environment = null,
        IProtocolCommandLocator? protocolLocator = null)
    {
        _env = environment ?? SystemCommandEnvironment.Instance;
        _shimResolver = shimResolver ?? new WindowsCommandShimResolver(_env);
        _protocolLocator = protocolLocator ?? NullProtocolCommandLocator.Instance;
    }

    public void RefreshEnvironment() => _shimResolver.RefreshEnvironment();

    public CommandProbeResult Probe(TargetProfile target, string? executableOverride = null)
    {
        ArgumentNullException.ThrowIfNull(target);

        var trimmedOverride = string.IsNullOrWhiteSpace(executableOverride)
            ? null
            : executableOverride.Trim();

        if (!target.IsDesktopApp)
        {
            return _shimResolver.Probe(trimmedOverride ?? target.Executable);
        }

        if (trimmedOverride is not null)
        {
            return _shimResolver.Probe(trimmedOverride);
        }

        var fromProtocol = LocateFromProtocol(target.ProtocolScheme);
        if (fromProtocol is not null)
        {
            return new CommandProbeResult(true, fromProtocol, new ResolvedCommand(fromProtocol, []));
        }

        foreach (var candidate in GetKnownDesktopCandidates(target))
        {
            if (_env.FileExists(candidate))
            {
                var fullPath = Path.GetFullPath(candidate);
                return new CommandProbeResult(true, fullPath, new ResolvedCommand(fullPath, []));
            }
        }

        if (HasRegisteredProtocol(target))
        {
            return new CommandProbeResult(true, null, null);
        }

        return new CommandProbeResult(false, null, null);
    }

    public bool HasRegisteredProtocol(TargetProfile target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(target.ProtocolScheme))
        {
            return false;
        }

        var scheme = target.ProtocolScheme.Trim();
        return LocateFromProtocol(scheme) is not null || _protocolLocator.IsProtocolRegistered(scheme);
    }

    public static string? TryExtractExecutableFromShellCommand(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        var trimmed = commandLine.Trim();
        if (trimmed.StartsWith('"'))
        {
            var closingQuote = trimmed.IndexOf('"', 1);
            if (closingQuote <= 1)
            {
                return null;
            }

            var quoted = trimmed[1..closingQuote].Trim();
            return string.IsNullOrWhiteSpace(quoted) ? null : quoted;
        }

        var exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex >= 0)
        {
            var candidate = trimmed[..(exeIndex + 4)].Trim();
            return string.IsNullOrWhiteSpace(candidate) ? null : candidate;
        }

        var firstSpace = trimmed.IndexOfAny([' ', '\t']);
        var token = firstSpace < 0 ? trimmed : trimmed[..firstSpace];
        return string.IsNullOrWhiteSpace(token) ? null : token.Trim();
    }

    private string? LocateFromProtocol(string? scheme)
    {
        if (string.IsNullOrWhiteSpace(scheme))
        {
            return null;
        }

        var shellCommand = _protocolLocator.GetProtocolCommand(scheme.Trim());
        var exePath = TryExtractExecutableFromShellCommand(shellCommand);
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return null;
        }

        if (Path.IsPathRooted(exePath))
        {
            return _env.FileExists(exePath) ? Path.GetFullPath(exePath) : null;
        }

        return _shimResolver.LocateExecutable(exePath);
    }

    private IEnumerable<string> GetKnownDesktopCandidates(TargetProfile target)
    {
        var localAppData = _env.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            yield break;
        }

        if (string.Equals(target.Transport, TargetTransports.OpenCodeDesktop, StringComparison.OrdinalIgnoreCase))
        {
            yield return Path.Combine(localAppData, "Programs", "ai.opencode.desktop", "opencode-desktop.exe");
            yield return Path.Combine(localAppData, "Programs", "ai.opencode.desktop", "OpenCode.exe");
            yield return Path.Combine(localAppData, "Programs", "@opencode-aidesktop", "OpenCode.exe");
            yield return Path.Combine(localAppData, "Programs", "OpenCode", "OpenCode.exe");
        }
        else if (string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase))
        {
            yield return Path.Combine(localAppData, "Programs", "@openchamberelectron", "OpenChamber.exe");
            yield return Path.Combine(localAppData, "Programs", "OpenChamber", "OpenChamber.exe");
        }
        else if (string.Equals(target.Id, "claude-desktop", StringComparison.OrdinalIgnoreCase))
        {
            yield return Path.Combine(localAppData, "Microsoft", "WindowsApps", "claude-desktop.exe");
            yield return Path.Combine(localAppData, "AnthropicClaude", "claude.exe");
            yield return Path.Combine(localAppData, "Programs", "Claude", "Claude.exe");
        }
        else if (string.Equals(target.Id, "chatgpt-desktop", StringComparison.OrdinalIgnoreCase))
        {
            yield return Path.Combine(localAppData, "Programs", "ChatGPT", "ChatGPT.exe");
            yield return Path.Combine(localAppData, "Programs", "Codex", "Codex.exe");
        }
    }
}
