using System.Runtime.InteropServices;

namespace AgentHere.Desktop.Shell;

internal static class ShellComHelpers
{
    private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    public static object? CreateShellWindows()
    {
        var shellWindowsType = Type.GetTypeFromCLSID(ClsidShellWindows, throwOnError: false);
        return shellWindowsType is null ? null : Activator.CreateInstance(shellWindowsType);
    }

    public static void ReleaseComObjectSafe(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            try
            {
                _ = Marshal.FinalReleaseComObject(comObject);
            }
            catch
            {
            }
        }
    }
}
