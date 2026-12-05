using System.IO;
using Microsoft.Win32;

namespace AgentHere.Desktop.Shell;

internal sealed record ClassicExplorerRegistrationStatus(
    bool IsRegistered,
    bool IsComplete,
    string? RegisteredDirectory,
    string? RegisteredDllPath);

internal static class ClassicExplorerIntegration
{
    public const string CommandClsid = "{7E4D92B1-8C35-4A6E-9F14-2B8D6C5E0A93}";
    private const string Win11ClassicMenuOverrideKey =
        @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";

    private const string CommandClsidKey = @"Software\Classes\CLSID\" + CommandClsid;
    private const string CommandInprocServerKey = CommandClsidKey + @"\InprocServer32";

    private static readonly (string KeyPath, bool SupportsMultiSelect)[] ContextMenuVerbKeys =
    [
        (@"Software\Classes\*\shell\AgentHereFile", true),
        (@"Software\Classes\Directory\shell\AgentHereDirectory", true),
        (@"Software\Classes\Drive\shell\AgentHereDirectory", true),
        (@"Software\Classes\Directory\Background\shell\AgentHereBackground", false),
        (@"Software\Classes\DesktopBackground\Shell\AgentHereBackground", false),
    ];

    public static bool IsWindows11ClassicMenuOverrideEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Win11ClassicMenuOverrideKey, writable: false);
            if (key is null)
            {
                return false;
            }

            return key.GetValue(string.Empty) is string value && value.Length == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static ClassicExplorerRegistrationStatus Inspect()
    {
        try
        {
            string? dllPath = null;
            string? threadingModel = null;
            using (var inprocKey = Registry.CurrentUser.OpenSubKey(CommandInprocServerKey, writable: false))
            {
                if (inprocKey is not null)
                {
                    dllPath = (inprocKey.GetValue(string.Empty) as string)?.Trim().Trim('"');
                    threadingModel = (inprocKey.GetValue("ThreadingModel") as string)?.Trim();
                }
            }

            var matchingVerbCount = 0;
            foreach (var (keyPath, _) in ContextMenuVerbKeys)
            {
                using var verbKey = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
                var handler = (verbKey?.GetValue("ExplorerCommandHandler") as string)?.Trim();
                if (string.Equals(handler, CommandClsid, StringComparison.OrdinalIgnoreCase))
                {
                    matchingVerbCount++;
                }
            }

            var hasComRegistration = !string.IsNullOrWhiteSpace(dllPath);
            var isRegistered = hasComRegistration || matchingVerbCount > 0;
            var isComplete = hasComRegistration &&
                string.Equals(threadingModel, "Apartment", StringComparison.OrdinalIgnoreCase) &&
                matchingVerbCount == ContextMenuVerbKeys.Length;

            string? registeredDirectory = null;
            if (!string.IsNullOrWhiteSpace(dllPath))
            {
                try
                {
                    registeredDirectory = Path.GetDirectoryName(Path.GetFullPath(dllPath));
                }
                catch (Exception)
                {
                    registeredDirectory = null;
                }
            }

            return new ClassicExplorerRegistrationStatus(
                IsRegistered: isRegistered,
                IsComplete: isComplete,
                RegisteredDirectory: registeredDirectory,
                RegisteredDllPath: dllPath);
        }
        catch (Exception)
        {
            return new ClassicExplorerRegistrationStatus(
                IsRegistered: false,
                IsComplete: false,
                RegisteredDirectory: null,
                RegisteredDllPath: null);
        }
    }

    public static void Register(string currentDirectory)
    {
        var dllPath = Path.Combine(currentDirectory, "AgentHere.ExplorerCommand.dll");

        using (var clsidKey = Registry.CurrentUser.CreateSubKey(CommandClsidKey, writable: true))
        {
            clsidKey?.SetValue(string.Empty, "AgentHere Shell Command", RegistryValueKind.String);
        }

        using (var inprocKey = Registry.CurrentUser.CreateSubKey(CommandInprocServerKey, writable: true))
        {
            inprocKey?.SetValue(string.Empty, dllPath, RegistryValueKind.String);
            inprocKey?.SetValue("ThreadingModel", "Apartment", RegistryValueKind.String);
        }

        foreach (var (keyPath, supportsMultiSelect) in ContextMenuVerbKeys)
        {
            using var verbKey = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
            if (verbKey is null)
            {
                continue;
            }

            verbKey.SetValue("ExplorerCommandHandler", CommandClsid, RegistryValueKind.String);
            if (supportsMultiSelect)
            {
                verbKey.SetValue("MultiSelectModel", "Player", RegistryValueKind.String);
            }
            else if (verbKey.GetValue("MultiSelectModel") is not null)
            {
                verbKey.DeleteValue("MultiSelectModel", throwOnMissingValue: false);
            }
        }
    }

    public static void Unregister()
    {
        foreach (var (keyPath, _) in ContextMenuVerbKeys)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            }
            catch (Exception)
            {
            }
        }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(CommandClsidKey, throwOnMissingSubKey: false);
        }
        catch (Exception)
        {
        }
    }
}
