using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Shell;

/// <summary>Opens a local file or folder clicked in the inline result, or shows it in File Explorer when opening is unsafe.</summary>
internal static partial class LocalPathOpener
{
    private const int ErrorNoAssociation = 1155;
    private const int ErrorCancelled = 1223;

    public static void Open(string fullPath)
    {
        if (Directory.Exists(fullPath))
        {
            StartExplorer(Quote(fullPath));
            return;
        }

        if (!File.Exists(fullPath))
        {
            return;
        }

        if (LocalPathOpenPolicy.ShouldRevealInsteadOfOpen(fullPath, IsDangerousExtension))
        {
            Reveal(fullPath);
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(fullPath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty,
            });
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorNoAssociation)
        {
            Reveal(fullPath);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            Reveal(fullPath);
        }
    }

    /// <summary>Selects the item in its parent folder, reusing an Explorer window that already shows that folder.</summary>
    public static void Reveal(string fullPath)
    {
        if (!TrySelectInExplorer(fullPath))
        {
            StartExplorer("/select," + Quote(fullPath));
        }
    }

    private static bool TrySelectInExplorer(string fullPath)
    {
        var pidl = IntPtr.Zero;
        try
        {
            if (SHParseDisplayName(fullPath, IntPtr.Zero, out pidl, 0, out _) != 0 || pidl == IntPtr.Zero)
            {
                return false;
            }

            return SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0) == 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or COMException)
        {
            return false;
        }
        finally
        {
            if (pidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
    }

    private static bool IsDangerousExtension(string extension)
    {
        try
        {
            return AssocIsDangerous(extension);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return true;
        }
    }

    private static void StartExplorer(string arguments)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
        }
    }

    private static string Quote(string path) => "\"" + path + "\"";

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr apidl, uint dwFlags);

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssocIsDangerous(string pszAssoc);
}
