using System.Runtime.CompilerServices;

namespace AgentHere.Desktop.Shell;

internal static class ProcessEnvironmentBootstrap
{
    [ModuleInitializer]
    internal static void Initialize() => EnsureWindowsDirectoryEnvironment();

    internal static void EnsureWindowsDirectoryEnvironment()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("windir")))
        {
            return;
        }

        var windowsDirectory = Environment.GetEnvironmentVariable("windir", EnvironmentVariableTarget.Machine);
        if (!string.IsNullOrWhiteSpace(windowsDirectory))
        {
            Environment.SetEnvironmentVariable("windir", windowsDirectory, EnvironmentVariableTarget.Process);
        }
    }
}
