using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public static class TerminalLaunchPlanBuilder
{
    public static TerminalLaunchPlan Build(
        string desktopExecutablePath,
        string payloadFilePath,
        string workingDirectory,
        string targetDisplayName,
        string? windowsTerminalPath,
        string? terminalWindowBehavior = null)
    {
        ValidateRequiredPaths(desktopExecutablePath, payloadFilePath);

        var safeTitle = SanitizeTitle(targetDisplayName, workingDirectory);

        if (!string.IsNullOrWhiteSpace(windowsTerminalPath))
        {
            return BuildWindowsTerminalPlan(
                windowsTerminalPath,
                desktopExecutablePath,
                payloadFilePath,
                workingDirectory,
                safeTitle,
                terminalWindowBehavior);
        }

        // Fallback when Windows Terminal is not installed: run the self-shim directly,
        // which allocates a console window via AllocConsole() and hosts the CLI cleanly.
        return new TerminalLaunchPlan(
            FileName: desktopExecutablePath,
            Arguments: ["--exec-payload", payloadFilePath],
            WorkingDirectory: workingDirectory,
            UsesWindowsTerminal: false);
    }

    public static TerminalLaunchPlan BuildForStandardTerminal(
        string terminalType,
        string terminalExecutablePath,
        string desktopExecutablePath,
        string payloadFilePath,
        string workingDirectory,
        string targetDisplayName,
        string? terminalWindowBehavior = null)
    {
        ValidateRequiredPaths(desktopExecutablePath, payloadFilePath);
        if (string.IsNullOrWhiteSpace(terminalExecutablePath))
        {
            throw new ArgumentException("Terminal executable path is required.", nameof(terminalExecutablePath));
        }

        var normalizedType = ClassicTerminalTypes.Normalize(terminalType);
        var trimmedExe = terminalExecutablePath.Trim();
        var safeTitle = SanitizeTitle(targetDisplayName, workingDirectory);

        return normalizedType switch
        {
            ClassicTerminalTypes.WindowsTerminal => BuildWindowsTerminalPlan(
                trimmedExe,
                desktopExecutablePath,
                payloadFilePath,
                workingDirectory,
                safeTitle,
                terminalWindowBehavior),

            ClassicTerminalTypes.WezTerm => new TerminalLaunchPlan(
                FileName: trimmedExe,
                Arguments:
                [
                    "start",
                    "--cwd", workingDirectory,
                    "--",
                    desktopExecutablePath,
                    "--exec-payload",
                    payloadFilePath,
                ],
                WorkingDirectory: workingDirectory,
                UsesWindowsTerminal: false),

            ClassicTerminalTypes.Alacritty => new TerminalLaunchPlan(
                FileName: trimmedExe,
                Arguments:
                [
                    "--working-directory", workingDirectory,
                    "--title", safeTitle,
                    "-e",
                    desktopExecutablePath,
                    "--exec-payload",
                    payloadFilePath,
                ],
                WorkingDirectory: workingDirectory,
                UsesWindowsTerminal: false),

            ClassicTerminalTypes.Tabby => new TerminalLaunchPlan(
                FileName: trimmedExe,
                Arguments:
                [
                    "run",
                    desktopExecutablePath,
                    payloadFilePath,
                ],
                WorkingDirectory: workingDirectory,
                UsesWindowsTerminal: false),

            _ => new TerminalLaunchPlan(
                FileName: trimmedExe,
                Arguments:
                [
                    desktopExecutablePath,
                    "--exec-payload",
                    payloadFilePath,
                ],
                WorkingDirectory: workingDirectory,
                UsesWindowsTerminal: false),
        };
    }

    private static TerminalLaunchPlan BuildWindowsTerminalPlan(
        string windowsTerminalPath,
        string desktopExecutablePath,
        string payloadFilePath,
        string workingDirectory,
        string safeTitle,
        string? terminalWindowBehavior)
    {
        // wt.exe treats unescaped ';' as a command separator even inside quoted arguments.
        var wtSafeCwd = EscapeWtSemicolons(workingDirectory);
        var wtSafeTitle = EscapeWtSemicolons(safeTitle);
        var wtSafeDesktopExe = EscapeWtSemicolons(desktopExecutablePath);
        var wtSafePayloadPath = EscapeWtSemicolons(payloadFilePath);
        var normalizedBehavior = TerminalWindowBehaviors.Normalize(terminalWindowBehavior);
        var (windowArg, subcommandArg) = normalizedBehavior switch
        {
            TerminalWindowBehaviors.NewWindow => ("new", "new-tab"),
            TerminalWindowBehaviors.SplitPane => ("0", "split-pane"),
            _ => ("0", "new-tab"),
        };

        return new TerminalLaunchPlan(
            FileName: windowsTerminalPath,
            Arguments:
            [
                "-w", windowArg,
                subcommandArg,
                "-d", wtSafeCwd,
                "--title", wtSafeTitle,
                "--",
                wtSafeDesktopExe,
                "--exec-payload",
                wtSafePayloadPath,
            ],
            WorkingDirectory: workingDirectory,
            UsesWindowsTerminal: true);
    }

    private static void ValidateRequiredPaths(string desktopExecutablePath, string payloadFilePath)
    {
        if (string.IsNullOrWhiteSpace(desktopExecutablePath))
        {
            throw new ArgumentException("Desktop executable path is required.", nameof(desktopExecutablePath));
        }

        if (string.IsNullOrWhiteSpace(payloadFilePath))
        {
            throw new ArgumentException("Payload file path is required.", nameof(payloadFilePath));
        }
    }

    private static string EscapeWtSemicolons(string value) =>
        value.Replace(";", "\\;", StringComparison.Ordinal);

    private static string SanitizeTitle(string targetDisplayName, string workingDirectory)
    {
        var folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(workingDirectory));
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = workingDirectory;
        }

        var name = string.IsNullOrWhiteSpace(targetDisplayName) ? "AI" : targetDisplayName.Trim();
        return $"{name} — {folderName}";
    }
}
