using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed class TerminalLauncher
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly TerminalHostProber _hostProber;
    private readonly TargetCommandBuilder _commandBuilder;

    public TerminalLauncher(
        WindowsCommandShimResolver? shimResolver = null,
        TerminalHostProber? hostProber = null)
    {
        var resolvedShim = shimResolver ?? new WindowsCommandShimResolver();
        _hostProber = hostProber ?? new TerminalHostProber(resolvedShim);
        _commandBuilder = new TargetCommandBuilder(resolvedShim);
    }

    public void Launch(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates,
        AppSettings settings,
        string? language = null)
    {
        var executionPayload = _commandBuilder.Build(
            target,
            invocation,
            templates,
            settings.NonInteractiveExitBehavior,
            language);
        var payloadPath = WriteTemporaryPayload(executionPayload);

        var desktopExe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Unable to determine current executable path.");
        var shimExe = Path.Combine(
            Path.GetDirectoryName(desktopExe) ?? AppContext.BaseDirectory,
            "AgentHere.Shim.exe");
        if (!File.Exists(shimExe))
        {
            TryDelete(payloadPath);
            throw new FileNotFoundException("Console shim executable was not found alongside AgentHere.Desktop.exe.", shimExe);
        }

        TerminalLaunchPlan plan;
        try
        {
            var terminalType = ClassicTerminalTypes.Normalize(settings.ClassicTerminalType);
            var overridePath = settings.GetTerminalPathOverride(terminalType);
            var probe = _hostProber.LocateStandardTerminal(terminalType, overridePath);

            if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
            {
                plan = TerminalLaunchPlanBuilder.BuildForStandardTerminal(
                    terminalType,
                    probe.LocatedPath,
                    shimExe,
                    payloadPath,
                    executionPayload.Cwd,
                    executionPayload.TargetDisplayName,
                    settings.TerminalWindowBehavior);
            }
            else if (string.Equals(terminalType, ClassicTerminalTypes.WindowsTerminal, StringComparison.OrdinalIgnoreCase) &&
                     !probe.HasOverride)
            {
                // Auto-fallback to console shim when default Windows Terminal is not installed.
                plan = TerminalLaunchPlanBuilder.Build(
                    shimExe,
                    payloadPath,
                    executionPayload.Cwd,
                    executionPayload.TargetDisplayName,
                    windowsTerminalPath: null,
                    settings.TerminalWindowBehavior);
            }
            else
            {
                var displayName = GetTerminalDisplayName(terminalType);
                var message = probe.HasOverride
                    ? Loc.Format("Str_Terminal_Err_TerminalOverrideNotFound", displayName, overridePath ?? string.Empty)
                    : Loc.Format("Str_Terminal_Err_TerminalNotDetected", displayName);
                throw new InvalidOperationException(message);
            }
        }
        catch
        {
            TryDelete(payloadPath);
            throw;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = plan.FileName,
            WorkingDirectory = Directory.Exists(plan.WorkingDirectory)
                ? plan.WorkingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        foreach (var arg in plan.Arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        try
        {
            using var started = Process.Start(startInfo);
            if (started is null)
            {
                TryDelete(payloadPath);
                throw new InvalidOperationException($"Unable to start '{plan.FileName}'.");
            }
        }
        catch
        {
            TryDelete(payloadPath);
            throw;
        }
    }

    private static string GetTerminalDisplayName(string terminalType) => terminalType switch
    {
        ClassicTerminalTypes.WezTerm => "WezTerm",
        ClassicTerminalTypes.Alacritty => "Alacritty",
        ClassicTerminalTypes.Tabby => "Tabby",
        ClassicTerminalTypes.Conhost => Loc.Get("Str_Settings_Terminal_ClassicApp_Conhost"),
        _ => "Windows Terminal",
    };

    private static string WriteTemporaryPayload(ExecutionPayload payload)
    {
        var directory = Path.Combine(Path.GetTempPath(), "AgentHere", "payloads");
        Directory.CreateDirectory(directory);
        CleanupStalePayloads(directory);

        var filePath = Path.Combine(directory, $"{Guid.NewGuid():N}.json");
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        File.WriteAllText(filePath, json, Utf8NoBom);
        return filePath;
    }

    private static void CleanupStalePayloads(string directory)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddHours(-6);
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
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
}
