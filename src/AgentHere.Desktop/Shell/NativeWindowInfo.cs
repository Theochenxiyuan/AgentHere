using System.Runtime.InteropServices;

namespace AgentHere.Desktop.Shell;

internal static partial class NativeWindowInfo
{
    private const uint GaParent = 1;
    private const int MaxFocusChainDepth = 32;

    public static unsafe string GetClassName(IntPtr hwnd)
    {
        var buffer = stackalloc char[256];
        var length = GetClassNameW(hwnd, buffer, 256);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    public static IntPtr FindChild(IntPtr parent, string className) =>
        FindWindowExW(parent, IntPtr.Zero, className, null);

    /// <summary>
    /// Returns the class names from the keyboard-focus window of <paramref name="topLevelWindow"/>'s thread
    /// up to that top-level window, or an empty list when the thread reports no focus.
    /// </summary>
    public static IReadOnlyList<string> GetFocusClassChain(IntPtr topLevelWindow)
    {
        var threadId = GetWindowThreadProcessId(topLevelWindow, out _);
        if (threadId == 0)
        {
            return [];
        }

        var info = new GuiThreadInfo { CbSize = Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(threadId, ref info) || info.HwndFocus == IntPtr.Zero)
        {
            return [];
        }

        var chain = new List<string>();
        for (var hwnd = info.HwndFocus; hwnd != IntPtr.Zero && chain.Count < MaxFocusChainDepth; hwnd = GetAncestor(hwnd, GaParent))
        {
            chain.Add(GetClassName(hwnd));
            if (hwnd == topLevelWindow)
            {
                break;
            }
        }

        return chain;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int CbSize;
        public int Flags;
        public IntPtr HwndActive;
        public IntPtr HwndFocus;
        public IntPtr HwndCapture;
        public IntPtr HwndMenuOwner;
        public IntPtr HwndMoveSize;
        public IntPtr HwndCaret;
        public int CaretLeft;
        public int CaretTop;
        public int CaretRight;
        public int CaretBottom;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static unsafe partial int GetClassNameW(IntPtr hWnd, char* lpClassName, int nMaxCount);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowExW(
        IntPtr hWndParent,
        IntPtr hWndChildAfter,
        string? lpszClass,
        string? lpszWindow);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo pgui);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
}
