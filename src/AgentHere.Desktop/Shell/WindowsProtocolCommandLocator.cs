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

    public bool IsProtocolRegistered(string scheme)
    {
        if (string.IsNullOrWhiteSpace(scheme))
        {
            return false;
        }

        var normalized = scheme.Trim();
        return HasProtocolKey(Registry.CurrentUser, normalized)
            || HasProtocolKey(Registry.LocalMachine, normalized);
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

    private static bool HasProtocolKey(RegistryKey root, string scheme)
    {
        try
        {
            using var schemeKey = root.OpenSubKey($@"Software\Classes\{scheme}");
            if (schemeKey is null)
            {
                return false;
            }

            // MSIX packages register "URL Protocol" on the scheme key without a Win32 shell\open\command subkey.
            if (schemeKey.GetValue("URL Protocol") is not null)
            {
                return true;
            }

            using var cmdKey = schemeKey.OpenSubKey(@"shell\open\command");
            var value = cmdKey?.GetValue(null) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            return false;
        }
    }
}
