using System.Runtime.InteropServices;
using AgentHere.Core.Activation;

namespace AgentHere.Desktop.Shell;

internal static class DesktopShellView
{
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;

    public static CapturedFileSelection? TryReadSelection()
    {
        object? shellWindowsObj = null;
        object? desktopObj = null;
        try
        {
            shellWindowsObj = ShellComHelpers.CreateShellWindows();
            if (shellWindowsObj is not IShellWindows shellWindows)
            {
                return null;
            }

            object location = CsidlDesktop;
            object? root = null;
            var hr = shellWindows.FindWindowSW(ref location, ref root, SwcDesktop, out _, SwfoNeedDispatch, out desktopObj);
            return hr == 0 && desktopObj is not null
                ? ShellFolderViewReader.TryReadSelection(desktopObj)
                : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            ShellComHelpers.ReleaseComObjectSafe(desktopObj);
            ShellComHelpers.ReleaseComObjectSafe(shellWindowsObj);
        }
    }

    // Only FindWindowSW is called; the preceding members keep the dual interface's vtable order.
    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        void GetCount();

        void Item();

        void NewEnum();

        void Register();

        void RegisterPending();

        void Revoke();

        void OnNavigate();

        void OnActivated();

        [PreserveSig]
        int FindWindowSW(
            [In, MarshalAs(UnmanagedType.Struct)] ref object pvarLoc,
            [In, MarshalAs(UnmanagedType.Struct)] ref object? pvarLocRoot,
            int swClass,
            out int phwnd,
            int swfwOptions,
            [MarshalAs(UnmanagedType.IDispatch)] out object? ppdispOut);
    }
}
