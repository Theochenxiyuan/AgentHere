using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;

namespace AgentHere.Shim;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static ConsoleCtrlDelegate? _ctrlHandler;

    private static int Main(string[] args)
    {
        try
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
        }

        var payloadPath = ParsePayloadPath(args);
        if (string.IsNullOrWhiteSpace(payloadPath))
        {
            WriteErrorAndPause("Missing payload path for --exec-payload.");
            return 2;
        }

        ExecutionPayload payload;
        try
        {
            var fullPath = Path.GetFullPath(payloadPath);
            var json = File.ReadAllText(fullPath, Encoding.UTF8);
            TryDeleteFile(fullPath);

            payload = JsonSerializer.Deserialize<ExecutionPayload>(json, JsonOptions)
                ?? throw new InvalidDataException("Execution payload JSON was empty.");
        }
        catch (Exception exception)
        {
            WriteErrorAndPause($"Failed to load launch payload: {exception.Message}");
            return 3;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(payload.TargetDisplayName))
            {
                try
                {
                    var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(payload.Cwd));
                    Console.Title = string.IsNullOrWhiteSpace(folder)
                        ? payload.TargetDisplayName
                        : $"{payload.TargetDisplayName} — {folder}";
                }
                catch (IOException)
                {
                }
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = payload.FileName,
                WorkingDirectory = Directory.Exists(payload.Cwd)
                    ? payload.Cwd
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = false,
                CreateNoWindow = false,
            };

            foreach (var arg in payload.Arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }

            // Let the child CLI/TUI handle Ctrl+C and Ctrl+Break without terminating this shim
            _ctrlHandler = ctrlType => ctrlType is 0 or 1;
            _ = SetConsoleCtrlHandler(_ctrlHandler, true);

            using var child = Process.Start(startInfo);
            if (child is null)
            {
                WriteErrorAndPause($"Failed to start '{payload.FileName}'.");
                return 4;
            }

            child.WaitForExit();
            if (payload.HoldOnExit && (!payload.HoldOnlyOnError || child.ExitCode != 0))
            {
                WriteCompletionAndPause(child.ExitCode, payload.Language);
            }

            return child.ExitCode;
        }
        catch (Exception exception)
        {
            var isChinese = AppLanguageModes.IsChinese(payload.Language);
            var hint = isChinese
                ? $"启动 {payload.TargetDisplayName} ({payload.FileName}) 失败：\n{exception.Message}\n\n请确认该 CLI 已安装并位于 PATH 中，或在设置中指定路径。"
                : $"Failed to launch {payload.TargetDisplayName} ({payload.FileName}):\n{exception.Message}\n\nPlease verify the CLI is installed and available on PATH, or configure its path in Settings.";
            WriteErrorAndPause(hint, payload.Language);
            return 5;
        }
    }

    private static string? ParsePayloadPath(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--exec-payload", StringComparison.OrdinalIgnoreCase))
            {
                return i + 1 < args.Length ? args[i + 1] : null;
            }
        }

        // Allow passing the payload path positionally without a '--' flag so
        // terminal CLI wrappers (such as Tabby's yargs parser) do not swallow it.
        if (args.Length == 1 && !string.IsNullOrWhiteSpace(args[0]) && !args[0].StartsWith('-'))
        {
            return args[0];
        }

        return null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void WriteCompletionAndPause(int exitCode, string? language)
    {
        try
        {
            var isChinese = AppLanguageModes.IsChinese(language);
            Console.WriteLine();
            Console.ForegroundColor = exitCode == 0 ? ConsoleColor.DarkGray : ConsoleColor.Yellow;
            Console.Write(isChinese
                ? $"[AgentHere] 执行完成（退出码 {exitCode}），按任意键关闭…"
                : $"[AgentHere] Completed (exit code {exitCode}). Press any key to close...");
            Console.ResetColor();
            _ = Console.ReadKey(intercept: true);
        }
        catch
        {
        }
    }

    private static void WriteErrorAndPause(string message, string? language = null)
    {
        try
        {
            var isChinese = AppLanguageModes.IsChinese(language);
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine("[AgentHere] " + message);
            Console.ResetColor();
            Console.Error.WriteLine();
            Console.Error.Write(isChinese ? "按任意键关闭…" : "Press any key to close...");
            _ = Console.ReadKey(intercept: true);
        }
        catch
        {
        }
    }

    private delegate bool ConsoleCtrlDelegate(uint ctrlType);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleCtrlHandler(ConsoleCtrlDelegate? handler, bool add);
}
