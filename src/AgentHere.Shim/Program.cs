using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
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
                WriteCompletionAndPause(child.ExitCode);
            }

            return child.ExitCode;
        }
        catch (Exception exception)
        {
            WriteErrorAndPause(
                $"Failed to launch {payload.TargetDisplayName} ({payload.FileName}):\n{exception.Message}\n\n" +
                "Please verify the CLI is installed and available on PATH, or edit targets.json.");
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

    private static void WriteCompletionAndPause(int exitCode)
    {
        try
        {
            Console.WriteLine();
            Console.ForegroundColor = exitCode == 0 ? ConsoleColor.DarkGray : ConsoleColor.Yellow;
            Console.Write($"[AgentHere] 执行完成（退出码 {exitCode}），按任意键关闭…");
            Console.ResetColor();
            _ = Console.ReadKey(intercept: true);
        }
        catch
        {
        }
    }

    private static void WriteErrorAndPause(string message)
    {
        try
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine("[AgentHere] " + message);
            Console.ResetColor();
            Console.Error.WriteLine();
            Console.Error.Write("Press any key to close...");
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
