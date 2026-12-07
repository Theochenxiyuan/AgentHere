using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgentHere.Desktop.Execution;

internal static unsafe partial class TernWindowActivator
{
    private const int SwRestore = 9;
    private const uint GwOwner = 4;

    /// <summary>Returns the top-most visible, unowned window of a process named <paramref name="processName"/>.</summary>
    public static IntPtr FindWindow(string processName)
    {
        var windows = new List<IntPtr>();
        var handle = GCHandle.Alloc(windows);
        try
        {
            _ = EnumWindows(&CollectWindow, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        var processMatches = new Dictionary<uint, bool>();
        foreach (var window in windows)
        {
            if (!IsWindowVisible(window) || GetWindow(window, GwOwner) != IntPtr.Zero)
            {
                continue;
            }

            _ = GetWindowThreadProcessId(window, out var pid);
            if (!processMatches.TryGetValue(pid, out var matches))
            {
                matches = IsProcessNamed(pid, processName);
                processMatches[pid] = matches;
            }

            if (matches)
            {
                return window;
            }
        }

        return IntPtr.Zero;
    }

    public static void Activate(IntPtr window)
    {
        if (IsIconic(window))
        {
            _ = ShowWindow(window, SwRestore);
        }

        _ = SetForegroundWindow(window);
        _ = BringWindowToTop(window);
    }

    [UnmanagedCallersOnly]
    private static int CollectWindow(IntPtr window, IntPtr state)
    {
        if (GCHandle.FromIntPtr(state).Target is List<IntPtr> windows)
        {
            windows.Add(window);
        }

        return 1;
    }

    private static bool IsProcessNamed(uint pid, string processName)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, processName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(delegate* unmanaged<IntPtr, IntPtr, int> callback, IntPtr state);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr window, uint command);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BringWindowToTop(IntPtr window);
}
