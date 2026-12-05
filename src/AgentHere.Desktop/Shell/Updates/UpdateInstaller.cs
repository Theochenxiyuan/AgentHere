using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using AgentHere.Core.Diagnostics;
using Microsoft.Win32;

namespace AgentHere.Desktop.Shell.Updates;

internal static class UpdateInstaller
{
    private const string UninstallKeyPath =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{7E4D92B1-8C35-4A6E-9F14-2B8D6C5E0A93}_is1";

    private static readonly Lazy<bool> RunningFromInstallLocation = new(DetectInstallLocation);

    /// <summary>
    /// Only copies placed by the installer update in place; hot-deployed or portable copies would be left behind.
    /// </summary>
    public static bool IsRunningFromInstallLocation => RunningFromInstallLocation.Value;

    /// <returns>The installer exit code, or <see cref="UpdateInstallerExit.ElevationCanceled"/> when UAC was dismissed.</returns>
    public static async Task<int> RunAsync(string installerPath)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = UpdateInstallerExit.Arguments,
                WorkingDirectory = Path.GetDirectoryName(installerPath) ?? string.Empty,
                UseShellExecute = true,
            });
            if (process is null)
            {
                return -1;
            }

            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == UpdateInstallerExit.ElevationCanceled)
        {
            return UpdateInstallerExit.ElevationCanceled;
        }
    }

    private static bool DetectInstallLocation()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(UninstallKeyPath);
                if (key?.GetValue("InstallLocation") is string location && !string.IsNullOrWhiteSpace(location))
                {
                    return UpdateInstallLocation.IsSameDirectory(location, AppContext.BaseDirectory);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
            }
        }

        return false;
    }
}
