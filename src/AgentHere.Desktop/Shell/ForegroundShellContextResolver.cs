using System.IO;
using System.Runtime.InteropServices;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal sealed record ForegroundShellContext(
    string FolderPath,
    CapturedFileSelection? Selection);

internal static class ForegroundShellContextResolver
{
    private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIOleWindow = new("00000114-0000-0000-C000-000000000046");

    /// <summary>
    /// Resolves the folder shown by a foreground File Explorer window (active tab) or the desktop,
    /// and optionally the files selected in its file list.
    /// </summary>
    public static ForegroundShellContext? TryCapture(IntPtr foregroundWindowHandle, bool captureSelection)
    {
        if (foregroundWindowHandle == IntPtr.Zero)
        {
            return null;
        }

        var className = NativeWindowInfo.GetClassName(foregroundWindowHandle);
        var isExplorerFrame =
            string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(className, "ExploreWClass", StringComparison.OrdinalIgnoreCase);
        var isDesktop = !isExplorerFrame && IsDesktopHost(foregroundWindowHandle, className);
        if (!isExplorerFrame && !isDesktop)
        {
            return null;
        }

        var readSelection = captureSelection &&
            HotkeyFileSelectionPolicy.IsFocusInFileList(NativeWindowInfo.GetFocusClassChain(foregroundWindowHandle));

        return isExplorerFrame
            ? TryCaptureExplorerWindow(foregroundWindowHandle, readSelection)
            : TryCaptureDesktop(readSelection);
    }

    private static bool IsDesktopHost(IntPtr hwnd, string className) =>
        (string.Equals(className, "Progman", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(className, "WorkerW", StringComparison.OrdinalIgnoreCase)) &&
        NativeWindowInfo.FindChild(hwnd, HotkeyFileSelectionPolicy.ShellViewWindowClass) != IntPtr.Zero;

    private static ForegroundShellContext? TryCaptureDesktop(bool readSelection)
    {
        var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktopPath) || !Directory.Exists(desktopPath))
        {
            return null;
        }

        return new ForegroundShellContext(
            WorkingDirectoryResolver.NormalizeDirectoryPath(desktopPath),
            readSelection ? DesktopShellView.TryReadSelection() : null);
    }

    private static ForegroundShellContext? TryCaptureExplorerWindow(IntPtr foregroundWindowHandle, bool readSelection)
    {
        var activeTabHwnd = NativeWindowInfo.FindChild(foregroundWindowHandle, "ShellTabWindowClass");

        object? shellWindowsObj = null;
        try
        {
            shellWindowsObj = ShellComHelpers.CreateShellWindows();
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

                    if (activeTabHwnd == IntPtr.Zero ||
                        (TryGetBrowserTabHwnd(itemObj, out var tabHwnd) && tabHwnd == activeTabHwnd))
                    {
                        return new ForegroundShellContext(
                            candidatePath,
                            readSelection ? ShellFolderViewReader.TryReadSelection(itemObj) : null);
                    }
                }
                catch
                {
                }
                finally
                {
                    ShellComHelpers.ReleaseComObjectSafe(itemObj);
                }
            }

            // Without a confirmed active tab, the selection could belong to another tab, so only the folder is kept.
            return fallbackSameWindowPath is null
                ? null
                : new ForegroundShellContext(fallbackSameWindowPath, Selection: null);
        }
        catch
        {
            return null;
        }
        finally
        {
            ShellComHelpers.ReleaseComObjectSafe(shellWindowsObj);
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
            ShellComHelpers.ReleaseComObjectSafe(selfObj);
            ShellComHelpers.ReleaseComObjectSafe(folderObj);
            ShellComHelpers.ReleaseComObjectSafe(documentObj);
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
            ShellComHelpers.ReleaseComObjectSafe(oleWindowObj);
        }

        return false;
    }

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
