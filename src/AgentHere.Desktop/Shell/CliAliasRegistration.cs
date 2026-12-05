using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Activation;
using Microsoft.Win32;

namespace AgentHere.Desktop.Shell;

internal static partial class CliAliasRegistration
{
    private const string EnvironmentKeyPath = "Environment";
    private const string PathValueName = "Path";
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    public static string AliasDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "bin");

    public static string AliasFilePath => Path.Combine(AliasDirectory, "agenthere.cmd");

    public static void Sync(string currentDirectory)
    {
        var desktopExe = Path.Combine(currentDirectory, "AgentHere.Desktop.exe");
        Directory.CreateDirectory(AliasDirectory);

        var script = BuildCmdWrapper(desktopExe);
        File.WriteAllText(AliasFilePath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        UpdateUserPath(existing => UserPathEditor.AddDirectory(existing, AliasDirectory));
    }

    public static void Unregister()
    {
        try
        {
            if (File.Exists(AliasFilePath))
            {
                File.Delete(AliasFilePath);
            }

            if (Directory.Exists(AliasDirectory) && !Directory.EnumerateFileSystemEntries(AliasDirectory).Any())
            {
                Directory.Delete(AliasDirectory, recursive: false);
            }
        }
        catch (Exception)
        {
        }

        UpdateUserPath(existing => UserPathEditor.RemoveDirectory(existing, AliasDirectory));
    }

    private static string BuildCmdWrapper(string desktopExePath)
    {
        var escapedExePath = desktopExePath.Replace("%", "%%", StringComparison.Ordinal);
        var isAsciiOnly = escapedExePath.All(ch => ch <= 0x7F);
        if (isAsciiOnly)
        {
            return $"@echo off\r\nstart \"\" \"{escapedExePath}\" %*\r\n";
        }

        return string.Join(
            "\r\n",
            "@echo off",
            "setlocal",
            "set \"_agenthere_cp=\"",
            "for /f \"tokens=2 delims=:\" %%a in ('chcp') do set \"_agenthere_cp=%%a\"",
            "chcp 65001 >nul",
            $"start \"\" \"{escapedExePath}\" %*",
            "if defined _agenthere_cp chcp %_agenthere_cp% >nul",
            "endlocal",
            string.Empty);
    }

    private static void UpdateUserPath(Func<string?, string> transform)
    {
        try
        {
            using var envKey = Registry.CurrentUser.CreateSubKey(EnvironmentKeyPath, writable: true);
            if (envKey is null)
            {
                return;
            }

            var currentRaw = envKey.GetValue(
                PathValueName,
                defaultValue: null,
                options: RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            var updated = transform(currentRaw);

            if (string.Equals(currentRaw ?? string.Empty, updated, StringComparison.Ordinal))
            {
                return;
            }

            var valueKind = envKey.GetValue(PathValueName) is not null
                ? envKey.GetValueKind(PathValueName)
                : RegistryValueKind.ExpandString;
            if (valueKind is not (RegistryValueKind.ExpandString or RegistryValueKind.String))
            {
                valueKind = RegistryValueKind.ExpandString;
            }

            envKey.SetValue(PathValueName, updated, valueKind);
            BroadcastEnvironmentChanged();
        }
        catch (Exception)
        {
        }
    }

    private static void BroadcastEnvironmentChanged()
    {
        try
        {
            _ = SendMessageTimeoutW(
                HwndBroadcast,
                WmSettingChange,
                UIntPtr.Zero,
                "Environment",
                SmtoAbortIfHung,
                1000,
                out _);
        }
        catch (Exception)
        {
        }
    }

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr SendMessageTimeoutW(
        IntPtr hWnd,
        uint msg,
        UIntPtr wParam,
        string lParam,
        uint fuFlags,
        uint uTimeout,
        out UIntPtr lpdwResult);
}
