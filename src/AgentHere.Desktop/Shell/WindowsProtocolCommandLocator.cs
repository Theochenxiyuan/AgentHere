using AgentHere.Core.Execution;
using Microsoft.Win32;

namespace AgentHere.Desktop.Shell;

internal sealed class WindowsProtocolCommandLocator : IProtocolCommandLocator
{
    public string? GetProtocolCommand(string scheme)
    {
        if (string.IsNullOrWhiteSpace(scheme))
        {
            return null;
        }

        var normalized = scheme.Trim();
        return ReadFromRoot(Registry.CurrentUser, normalized)
            ?? ReadFromRoot(Registry.LocalMachine, normalized);
    }

    private static string? ReadFromRoot(RegistryKey root, string scheme)
    {
        try
        {
            using var key = root.OpenSubKey($@"Software\Classes\{scheme}\shell\open\command");
            var value = key?.GetValue(null) as string;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            return null;
        }
    }
}
