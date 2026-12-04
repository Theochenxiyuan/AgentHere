using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal static partial class ForegroundExplorerPathResolver
{
    private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIServiceProvider = new("6D5140C1-7436-11CE-8034-00AA006009FA");
    private static readonly Guid IidIOleWindow = new("00000114-0000-0000-C000-000000000046");

    public static string? TryGetActiveFolderPath(IntPtr foregroundWindowHandle)
    {
        if (foregroundWindowHandle == IntPtr.Zero)
        {
            return null;
        }

        var className = GetWindowClassName(foregroundWindowHandle);
        if (!string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(className, "ExploreWClass", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var activeTabHwnd = FindWindowEx(foregroundWindowHandle, IntPtr.Zero, "ShellTabWindowClass", null);

        object? shellWindowsObj = null;
        try
        {
            var shellWindowsType = Type.GetTypeFromCLSID(ClsidShellWindows, throwOnError: false);
            if (shellWindowsType is null)
            {
                return null;
            }

            shellWindowsObj = Activator.CreateInstance(shellWindowsType);
            if (shellWindowsObj is null)
            {
                return null;
            }

            dynamic shellWindows = shellWindowsObj;
            int count = shellWindows.Count;
            string? fallbackSameWindowPath = null;

            for (var i = 0; i < count; i++)
            {
                object? itemObj = null;
                try
                {
                    itemObj = shellWindows.Item(i);
                    if (itemObj is null)
                    {
                        continue;
                    }

                    dynamic browser = itemObj;
                    long hwndRaw = browser.HWND;
                    if (new IntPtr(hwndRaw) != foregroundWindowHandle)
                    {
                        continue;
                    }

                    var candidatePath = ExtractFolderPath(browser);
                    if (string.IsNullOrWhiteSpace(candidatePath))
                    {
                        continue;
                    }

                    fallbackSameWindowPath ??= candidatePath;

                    if (activeTabHwnd == IntPtr.Zero)
                    {
                        return candidatePath;
                    }

                    if (TryGetBrowserTabHwnd(itemObj, out var tabHwnd) && tabHwnd == activeTabHwnd)
                    {
                        return candidatePath;
                    }
                }
                catch
                {
                }
                finally
                {
                    ReleaseComObjectSafe(itemObj);
                }
            }

            return fallbackSameWindowPath;
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComObjectSafe(shellWindowsObj);
        }
    }

    private static string? ExtractFolderPath(dynamic browser)
    {
        string? locationUrl = null;
        try
        {
            locationUrl = browser.LocationURL as string;
        }
        catch
        {
        }

        if (!string.IsNullOrWhiteSpace(locationUrl) &&
            Uri.TryCreate(locationUrl, UriKind.Absolute, out var uri) &&
            uri.IsFile &&
            !string.IsNullOrWhiteSpace(uri.LocalPath) &&
            Directory.Exists(uri.LocalPath))
        {
            return WorkingDirectoryResolver.NormalizeDirectoryPath(uri.LocalPath);
        }

        object? documentObj = null;
        object? folderObj = null;
        object? selfObj = null;
        try
        {
            documentObj = browser.Document;
            if (documentObj is not null)
            {
                dynamic document = documentObj;
                folderObj = document.Folder;
                if (folderObj is not null)
                {
                    dynamic folder = folderObj;
                    selfObj = folder.Self;
                    if (selfObj is not null)
                    {
                        dynamic self = selfObj;
                        if (self.Path is string rawPath &&
                            !string.IsNullOrWhiteSpace(rawPath) &&
                            Directory.Exists(rawPath))
                        {
                            return WorkingDirectoryResolver.NormalizeDirectoryPath(rawPath);
                        }
                    }
                }
            }
        }
        catch
        {
        }
        finally
        {
            ReleaseComObjectSafe(selfObj);
            ReleaseComObjectSafe(folderObj);
            ReleaseComObjectSafe(documentObj);
        }

        return null;
    }

    private static bool TryGetBrowserTabHwnd(object browserObj, out IntPtr tabHwnd)
    {
        tabHwnd = IntPtr.Zero;
        if (browserObj is not IComServiceProvider serviceProvider)
        {
            return false;
        }

        var sid = SidSTopLevelBrowser;
        var iid = IidIOleWindow;
        var hr = serviceProvider.QueryService(ref sid, ref iid, out var oleWindowObj);
        if (hr != 0 || oleWindowObj is null)
        {
            return false;
        }

        try
        {
            if (oleWindowObj is IOleWindow oleWindow && oleWindow.GetWindow(out var hwnd) == 0)
            {
                tabHwnd = hwnd;
                return hwnd != IntPtr.Zero;
            }
        }
        finally
        {
            ReleaseComObjectSafe(oleWindowObj);
        }

        return false;
    }

    private static unsafe string GetWindowClassName(IntPtr hwnd)
    {
        var buffer = stackalloc char[256];
        var length = GetClassNameW(hwnd, buffer, 256);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    private static void ReleaseComObjectSafe(object? comObject)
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

    [LibraryImport("user32.dll", SetLastError = true)]
    private static unsafe partial int GetClassNameW(IntPtr hWnd, char* lpClassName, int nMaxCount);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowExW(
        IntPtr hWndParent,
        IntPtr hWndChildAfter,
        string? lpszClass,
        string? lpszWindow);

    private static IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName) =>
        FindWindowExW(parent, childAfter, className, windowName);

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IComServiceProvider
    {
        [PreserveSig]
        int QueryService(
            ref Guid guidService,
            ref Guid riid,
            [MarshalAs(UnmanagedType.IUnknown)] out object? ppvObject);
    }

    [ComImport]
    [Guid("00000114-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        [PreserveSig]
        int GetWindow(out IntPtr phwnd);

        [PreserveSig]
        int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
    }
}
