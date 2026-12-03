using System.IO;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Execution;

internal sealed record TerminalHostProbeResult(
    bool Found,
    string? LocatedPath,
    bool HasOverride);

internal sealed class TerminalHostProber
{
    private readonly WindowsCommandShimResolver _shimResolver;

    public TerminalHostProber(WindowsCommandShimResolver? shimResolver = null)
    {
        _shimResolver = shimResolver ?? new WindowsCommandShimResolver();
    }

    public TerminalHostProbeResult LocateStandardTerminal(string terminalType, string? overridePath)
    {
        var normalizedType = ClassicTerminalTypes.Normalize(terminalType);
        var normalizedOverride = NormalizeUserPath(overridePath);
        if (!string.IsNullOrWhiteSpace(normalizedOverride))
        {
            var overrideLocated = ResolveExecutableOrPath(normalizedOverride);
            return new TerminalHostProbeResult(overrideLocated is not null, overrideLocated, HasOverride: true);
        }

        return normalizedType switch
        {
            ClassicTerminalTypes.WindowsTerminal => LocateFromCandidates(
                ["wt.exe"],
                [
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Microsoft",
                        "WindowsApps",
                        "wt.exe"),
                ]),

            ClassicTerminalTypes.WezTerm => LocateFromCandidates(
                ["wezterm-gui.exe", "wezterm.exe"],
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WezTerm", "wezterm-gui.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "WezTerm", "wezterm-gui.exe"),
                ]),

            ClassicTerminalTypes.Alacritty => LocateFromCandidates(
                ["alacritty.exe"],
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Alacritty", "alacritty.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Alacritty", "alacritty.exe"),
                ]),

            ClassicTerminalTypes.Tabby => LocateFromCandidates(
                ["Tabby.exe", "tabby.exe"],
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tabby", "Tabby.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tabby", "Tabby.exe"),
                ]),

            ClassicTerminalTypes.Conhost => LocateFromCandidates(
                ["conhost.exe"],
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "conhost.exe"),
                ]),

            _ => new TerminalHostProbeResult(false, null, HasOverride: false),
        };
    }

    public TerminalHostProbeResult LocateAgentEnvironment(string agentEnvironment, string? overridePath)
    {
        return AgentTerminalEnvironments.Normalize(agentEnvironment) switch
        {
            AgentTerminalEnvironments.Kero => LocateKeroApp(overridePath),
            _ => LocateHerdrApp(overridePath),
        };
    }

    public TerminalHostProbeResult LocateHerdrApp(string? overridePath)
    {
        var normalizedOverride = NormalizeUserPath(overridePath);
        if (!string.IsNullOrWhiteSpace(normalizedOverride))
        {
            var overrideLocated = ResolveExecutableOrPath(normalizedOverride);
            return new TerminalHostProbeResult(overrideLocated is not null, overrideLocated, HasOverride: true);
        }

        return LocateFromCandidates(
            ["herdr-app.exe", "herdr-app"],
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "herdr-app", "herdr-app.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".herdr", "herdr-app.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "herdr-app", "herdr-app.exe"),
            ]);
    }

    public TerminalHostProbeResult LocateKeroApp(string? overridePath)
    {
        var normalizedOverride = NormalizeUserPath(overridePath);
        if (!string.IsNullOrWhiteSpace(normalizedOverride))
        {
            var overrideLocated = ResolveExecutableOrPath(normalizedOverride);
            return new TerminalHostProbeResult(overrideLocated is not null, overrideLocated, HasOverride: true);
        }

        var appDataKeroBin = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "kero",
            "bin");
        var linkedGuiExe = TryReadLinkedKeroTarget(appDataKeroBin);
        if (!string.IsNullOrWhiteSpace(linkedGuiExe))
        {
            return new TerminalHostProbeResult(true, linkedGuiExe, HasOverride: false);
        }

        var knownGuiPaths = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Kero", "Kero.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "kero", "kero.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kero", "Kero.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kero", "Kero.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Kero", "Kero.exe"),
        };

        foreach (var candidate in knownGuiPaths)
        {
            if (File.Exists(candidate))
            {
                return new TerminalHostProbeResult(true, candidate, HasOverride: false);
            }
        }

        foreach (var command in new[] { "kero.exe", "kero" })
        {
            var fromPath = _shimResolver.LocateExecutable(command);
            if (!string.IsNullOrWhiteSpace(fromPath))
            {
                return new TerminalHostProbeResult(true, ResolveKeroGuiExecutable(fromPath), HasOverride: false);
            }
        }

        var cliCopyPath = Path.Combine(appDataKeroBin, "kero.exe");
        if (File.Exists(cliCopyPath))
        {
            return new TerminalHostProbeResult(true, ResolveKeroGuiExecutable(cliCopyPath), HasOverride: false);
        }

        return new TerminalHostProbeResult(false, null, HasOverride: false);
    }

    public static string ResolveKeroGuiExecutable(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return executablePath;
        }

        var dir = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            return executablePath;
        }

        var linked = TryReadLinkedKeroTarget(dir);
        return !string.IsNullOrWhiteSpace(linked) ? linked : executablePath;
    }

    private static string? TryReadLinkedKeroTarget(string directory)
    {
        try
        {
            var targetFile = Path.Combine(directory, "kero.target");
            if (!File.Exists(targetFile))
            {
                return null;
            }

            var content = File.ReadAllText(targetFile);
            var targetExe = KeroCommandBuilder.TryReadTargetExecutableFromLinkFile(content);
            return !string.IsNullOrWhiteSpace(targetExe) && File.Exists(targetExe)
                ? targetExe
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private TerminalHostProbeResult LocateFromCandidates(
        IReadOnlyList<string> pathCommands,
        IReadOnlyList<string> knownFilePaths)
    {
        foreach (var command in pathCommands)
        {
            var fromPath = _shimResolver.LocateExecutable(command);
            if (!string.IsNullOrWhiteSpace(fromPath))
            {
                return new TerminalHostProbeResult(true, fromPath, HasOverride: false);
            }
        }

        foreach (var candidate in knownFilePaths)
        {
            if (File.Exists(candidate))
            {
                return new TerminalHostProbeResult(true, candidate, HasOverride: false);
            }
        }

        return new TerminalHostProbeResult(false, null, HasOverride: false);
    }

    private string? ResolveExecutableOrPath(string rawPath)
    {
        var expanded = Environment.ExpandEnvironmentVariables(rawPath);
        var hasPathSeparator = expanded.Contains(Path.DirectorySeparatorChar) ||
            expanded.Contains(Path.AltDirectorySeparatorChar) ||
            Path.IsPathRooted(expanded);

        if (hasPathSeparator)
        {
            try
            {
                var full = Path.GetFullPath(expanded);
                return File.Exists(full) ? full : null;
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }

        return _shimResolver.LocateExecutable(expanded);
    }

    private static string? NormalizeUserPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            trimmed = trimmed[1..^1].Trim();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
