using System.IO;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Shell;
using Microsoft.Win32;

namespace AgentHere.Desktop.Execution;

internal sealed record TerminalHostProbeResult(
    bool Found,
    string? LocatedPath,
    bool HasOverride);

internal sealed class TerminalHostProber
{
    private const string TernGuiFileName = "tern.exe";
    private const string TernCliFileName = "tern.com";
    private const string TernUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{53844E95-3359-4097-B2A4-2E370342389F}_is1";

    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly IProtocolCommandLocator _protocolLocator;

    public TerminalHostProber(
        WindowsCommandShimResolver? shimResolver = null,
        IProtocolCommandLocator? protocolLocator = null)
    {
        _shimResolver = shimResolver ?? new WindowsCommandShimResolver();
        _protocolLocator = protocolLocator ?? new WindowsProtocolCommandLocator();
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
            AgentTerminalEnvironments.Tern => LocateTernApp(overridePath),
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

    public TerminalHostProbeResult LocateTernApp(string? overridePath)
    {
        var normalizedOverride = NormalizeUserPath(overridePath);
        if (!string.IsNullOrWhiteSpace(normalizedOverride))
        {
            var overrideLocated = ResolveExecutableOrPath(normalizedOverride);
            var overrideGui = overrideLocated is null ? null : ResolveTernGuiExecutable(overrideLocated);
            return new TerminalHostProbeResult(overrideGui is not null, overrideGui, HasOverride: true);
        }

        foreach (var candidate in EnumerateTernCandidates())
        {
            var gui = ResolveTernGuiExecutable(candidate);
            if (gui is not null)
            {
                return new TerminalHostProbeResult(true, gui, HasOverride: false);
            }
        }

        return new TerminalHostProbeResult(false, null, HasOverride: false);
    }

    /// <summary>`tern.exe` is a GUI-subsystem binary without usable stdout; scripting goes through the console `tern.com` beside it.</summary>
    public static string ResolveTernCliExecutable(string ternGuiPath) =>
        Path.Combine(Path.GetDirectoryName(ternGuiPath) ?? string.Empty, TernCliFileName);

    private IEnumerable<string> EnumerateTernCandidates()
    {
        var fromProtocol = TargetProber.TryExtractExecutableFromShellCommand(_protocolLocator.GetProtocolCommand("tern"));
        if (!string.IsNullOrWhiteSpace(fromProtocol))
        {
            yield return fromProtocol;
        }

        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            var installLocation = TryReadTernInstallLocation(root);
            if (!string.IsNullOrWhiteSpace(installLocation))
            {
                yield return Path.Combine(installLocation, TernGuiFileName);
            }
        }

        foreach (var command in new[] { TernCliFileName, TernGuiFileName })
        {
            var fromPath = _shimResolver.LocateExecutable(command);
            if (!string.IsNullOrWhiteSpace(fromPath))
            {
                yield return fromPath;
            }
        }

        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Tern", TernGuiFileName);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tern", TernGuiFileName);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tern", TernGuiFileName);
    }

    private static string? ResolveTernGuiExecutable(string executablePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(executablePath));
            if (string.IsNullOrWhiteSpace(dir))
            {
                return null;
            }

            var gui = Path.Combine(dir, TernGuiFileName);
            return File.Exists(gui) && File.Exists(Path.Combine(dir, TernCliFileName)) ? gui : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string? TryReadTernInstallLocation(RegistryKey root)
    {
        try
        {
            using var key = root.OpenSubKey(TernUninstallKey);
            var value = key?.GetValue("InstallLocation") as string;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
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
