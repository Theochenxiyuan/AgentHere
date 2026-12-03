using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Execution;

internal sealed class TerminalLauncher
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly TargetCommandBuilder _commandBuilder;

    public TerminalLauncher(WindowsCommandShimResolver? shimResolver = null)
    {
        _shimResolver = shimResolver ?? new WindowsCommandShimResolver();
        _commandBuilder = new TargetCommandBuilder(_shimResolver);
    }

    public void Launch(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates,
        string? nonInteractiveExitBehavior = null,
        string? language = null,
        string? terminalWindowBehavior = null)
    {
        var executionPayload = _commandBuilder.Build(target, invocation, templates, nonInteractiveExitBehavior, language);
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

        var wtPath = FindWindowsTerminal();

        var plan = TerminalLaunchPlanBuilder.Build(
            shimExe,
            payloadPath,
            executionPayload.Cwd,
            executionPayload.TargetDisplayName,
            wtPath,
            terminalWindowBehavior);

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

    private string? FindWindowsTerminal()
    {
        var fromPath = _shimResolver.LocateExecutable("wt.exe");
        if (!string.IsNullOrWhiteSpace(fromPath))
        {
            return fromPath;
        }

        var windowsAppsWt = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            "wt.exe");
        return File.Exists(windowsAppsWt) ? windowsAppsWt : null;
    }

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
