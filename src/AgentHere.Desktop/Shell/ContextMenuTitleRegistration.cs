using AgentHere.Core.Config;
using Microsoft.Win32;

namespace AgentHere.Desktop.Shell;

internal static class ContextMenuTitleRegistration
{
    private const string SettingsKeyPath = @"Software\AgentHere";
    private const string ValueName = "ContextMenuTitle";

    public static void Sync(string? title)
    {
        try
        {
            var normalized = AppSettings.NormalizeContextMenuTitle(title);
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(normalized) ||
                string.Equals(normalized, AppSettings.DefaultContextMenuTitle, StringComparison.Ordinal))
            {
                if (key.GetValue(ValueName) is not null)
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
            }
            else
            {
                key.SetValue(ValueName, normalized, RegistryValueKind.String);
            }
        }
        catch (Exception)
        {
        }
    }
}
