using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal readonly record struct ScreenPixelRect(int Left, int Top, int Right, int Bottom)
{
    public int CenterX => Left + ((Right - Left) / 2);
    public int CenterY => Top + ((Bottom - Top) / 2);
}

internal static partial class WindowPlacementHelper
{
    private const uint MonitorDefaultToPrimary = 0x00000001;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const int EffectiveDpi = 0;
    private const int DwmwaTransitionsForcedisabled = 3;
    private const int DwmwaCloak = 13;

    public static ScreenPoint? TryGetCursorPosition() =>
        GetCursorPos(out var point) ? new ScreenPoint(point.X, point.Y) : null;

    public static void DisableDwmTransitions(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var disabled = 1;
        _ = DwmSetWindowAttribute(handle, DwmwaTransitionsForcedisabled, ref disabled, sizeof(int));
    }

    public static void SetWindowCloaked(Window window, bool cloaked)
    {
        var interop = new WindowInteropHelper(window);
        var handle = cloaked ? interop.EnsureHandle() : interop.Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaCloak, ref value, sizeof(int));
    }

    public static void PlaceLauncherWindow(
        Window window,
        ScreenPoint? cursorPosition,
        long explorerWindowHandle,
        string? placementMode = null)
    {
        var normalizedMode = LauncherPlacementModes.Normalize(placementMode);
        NativePoint anchor;
        IntPtr monitor;

        if (string.Equals(normalizedMode, LauncherPlacementModes.PrimaryCenter, StringComparison.OrdinalIgnoreCase))
        {
            anchor = new NativePoint { X = 0, Y = 0 };
            monitor = MonitorFromPoint(anchor, MonitorDefaultToPrimary);
        }
        else if (LauncherPlacementModes.IsNearCursor(normalizedMode))
        {
            if (cursorPosition is not null)
            {
                anchor = new NativePoint { X = cursorPosition.X, Y = cursorPosition.Y };
            }
            else if (!GetCursorPos(out anchor) && !TryGetWindowCenter(explorerWindowHandle, out anchor))
            {
                anchor = new NativePoint();
            }

            monitor = MonitorFromPoint(anchor, MonitorDefaultToNearest);
        }
        else
        {
            if (cursorPosition is not null)
            {
                anchor = new NativePoint { X = cursorPosition.X, Y = cursorPosition.Y };
            }
            else if (TryGetWindowCenter(explorerWindowHandle, out var center))
            {
                anchor = center;
            }
            else if (!GetCursorPos(out anchor))
            {
                anchor = new NativePoint();
            }

            monitor = MonitorFromPoint(anchor, MonitorDefaultToNearest);
        }

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        var dpi = GetMonitorDpi(monitor);
        var scale = dpi / 96d;

        var workWidth = info.Work.Right - info.Work.Left;
        var workHeight = info.Work.Bottom - info.Work.Top;

        var maxLogicalWidth = workWidth / scale;
        double logicalWidth;
        double logicalHeight;
        if (window.IsVisible)
        {
            logicalWidth = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
            if (logicalWidth > maxLogicalWidth)
            {
                window.Width = maxLogicalWidth;
                window.UpdateLayout();
                logicalWidth = window.ActualWidth > 0 ? Math.Min(window.ActualWidth, maxLogicalWidth) : maxLogicalWidth;
            }

            logicalHeight = window.ActualHeight > 0 ? window.ActualHeight : (double.IsNaN(window.Height) ? 260 : window.Height);
        }
        else
        {
            logicalWidth = !double.IsNaN(window.Width) && window.Width > 0
                ? window.Width
                : (window.ActualWidth > 0 ? window.ActualWidth : 648);
            if (logicalWidth > maxLogicalWidth)
            {
                window.Width = maxLogicalWidth;
                logicalWidth = maxLogicalWidth;
            }

            logicalHeight = MeasureHiddenWindowHeight(window, logicalWidth);
        }

        var pixelWidth = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        var pixelHeight = Math.Max(1, (int)Math.Round(logicalHeight * scale));

        int x;
        int y;
        if (LauncherPlacementModes.IsNearCursor(normalizedMode))
        {
            var margin = (int)Math.Round(12 * scale);
            var shadowPad = (int)Math.Round(18 * scale);
            var cursorOffsetAbove = (int)Math.Round(14 * scale);
            var cursorOffsetBelow = (int)Math.Round(16 * scale);
            var minX = Math.Min(info.Work.Left + margin, Math.Max(info.Work.Left, info.Work.Right - pixelWidth));
            var maxX = Math.Max(minX, info.Work.Right - pixelWidth - margin);
            var minY = Math.Min(info.Work.Top + margin, Math.Max(info.Work.Top, info.Work.Bottom - pixelHeight));
            var maxY = Math.Max(minY, info.Work.Bottom - pixelHeight - margin);

            var preferredX = anchor.X - (pixelWidth / 2);
            var preferredY = string.Equals(normalizedMode, LauncherPlacementModes.CursorAbove, StringComparison.OrdinalIgnoreCase)
                ? anchor.Y - pixelHeight + shadowPad - cursorOffsetAbove
                : anchor.Y + cursorOffsetBelow;

            x = Math.Clamp(preferredX, minX, maxX);
            y = Math.Clamp(preferredY, minY, maxY);
        }
        else
        {
            // Center horizontally and position slightly above vertical center (Spotlight/Raycast style)
            x = info.Work.Left + ((workWidth - pixelWidth) / 2);
            y = info.Work.Top + (int)Math.Round((workHeight - pixelHeight) * 0.36);

            x = Math.Clamp(x, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - pixelWidth));
            y = Math.Clamp(y, info.Work.Top, Math.Max(info.Work.Top, info.Work.Bottom - pixelHeight));
        }

        if (double.IsNaN(window.Left) || double.IsNaN(window.Top))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = x / scale;
            window.Top = y / scale;
        }

        var handle = new WindowInteropHelper(window).EnsureHandle();
        if (handle != IntPtr.Zero)
        {
            _ = SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }
        else
        {
            window.Left = x / scale;
            window.Top = y / scale;
        }
    }

    private static double MeasureHiddenWindowHeight(Window window, double logicalWidth)
    {
        if (window.Content is System.Windows.UIElement content)
        {
            content.Measure(new System.Windows.Size(logicalWidth, double.PositiveInfinity));
            var desiredHeight = content.DesiredSize.Height;
            if (!double.IsNaN(desiredHeight) && !double.IsInfinity(desiredHeight) && desiredHeight > 0)
            {
                return desiredHeight;
            }
        }

        return window.ActualHeight > 0 ? window.ActualHeight : (double.IsNaN(window.Height) ? 260 : window.Height);
    }

    public static void PlaceContextMenuNearCursor(Window window)
    {
        if (!GetCursorPos(out var cursor))
        {
            cursor = new NativePoint();
        }

        var monitor = MonitorFromPoint(cursor, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        var dpi = GetMonitorDpi(monitor);
        var scale = dpi / 96d;
        var logicalWidth = window.ActualWidth > 0 ? window.ActualWidth : 180;
        var logicalHeight = window.ActualHeight > 0 ? window.ActualHeight : 100;
        var pixelWidth = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        var pixelHeight = Math.Max(1, (int)Math.Round(logicalHeight * scale));
        var shadowPad = (int)Math.Round(10 * scale);
        var gap = (int)Math.Round(6 * scale);

        // Prefer opening above and aligned to cursor horizontally (standard Windows 11 tray behavior).
        var preferredX = cursor.X - shadowPad;
        if (preferredX + pixelWidth > info.Work.Right + shadowPad)
        {
            preferredX = cursor.X - pixelWidth + shadowPad;
        }

        var aboveY = cursor.Y - pixelHeight + shadowPad - gap;
        var belowY = cursor.Y - shadowPad + gap;
        var preferredY = aboveY >= info.Work.Top - shadowPad ? aboveY : belowY;

        var minX = info.Work.Left - shadowPad;
        var maxX = Math.Max(minX, info.Work.Right - pixelWidth + shadowPad);
        var minY = info.Work.Top - shadowPad;
        var maxY = Math.Max(minY, info.Work.Bottom - pixelHeight + shadowPad);

        var x = Math.Clamp(preferredX, minX, maxX);
        var y = Math.Clamp(preferredY, minY, maxY);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            _ = SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }
        else
        {
            window.Left = x / scale;
            window.Top = y / scale;
        }
    }

    public static bool TryGetElementScreenBounds(System.Windows.FrameworkElement element, out ScreenPixelRect bounds)
    {
        bounds = default;
        if (!element.IsLoaded || element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            return false;
        }

        try
        {
            var topLeft = element.PointToScreen(new System.Windows.Point(0, 0));
            var bottomRight = element.PointToScreen(new System.Windows.Point(element.ActualWidth, element.ActualHeight));
            bounds = new ScreenPixelRect(
                Left: (int)Math.Round(topLeft.X),
                Top: (int)Math.Round(topLeft.Y),
                Right: (int)Math.Round(bottomRight.X),
                Bottom: (int)Math.Round(bottomRight.Y));
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static bool TryGetWindowScreenBounds(Window window, out ScreenPixelRect bounds)
    {
        bounds = default;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect))
        {
            return false;
        }

        bounds = new ScreenPixelRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return true;
    }

    public static void PlaceFloatingToastCentered(Window window, ScreenPixelRect? anchorBounds)
    {
        IntPtr monitor;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

        int centerX;
        int centerY;
        if (anchorBounds is { } anchor)
        {
            var point = new NativePoint { X = anchor.CenterX, Y = anchor.CenterY };
            monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
            if (!GetMonitorInfo(monitor, ref info))
            {
                return;
            }

            centerX = anchor.CenterX;
            centerY = anchor.CenterY;
        }
        else
        {
            monitor = MonitorFromPoint(new NativePoint(), MonitorDefaultToPrimary);
            if (!GetMonitorInfo(monitor, ref info))
            {
                return;
            }

            centerX = info.Work.Left + ((info.Work.Right - info.Work.Left) / 2);
            centerY = info.Work.Top + (int)Math.Round((info.Work.Bottom - info.Work.Top) * 0.36);
        }

        var dpi = GetMonitorDpi(monitor);
        var scale = dpi / 96d;
        var logicalWidth = window.ActualWidth > 0 ? window.ActualWidth : 240;
        var logicalHeight = window.ActualHeight > 0 ? window.ActualHeight : 56;
        var pixelWidth = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        var pixelHeight = Math.Max(1, (int)Math.Round(logicalHeight * scale));
        var margin = (int)Math.Round(12 * scale);

        var minX = Math.Min(info.Work.Left + margin, Math.Max(info.Work.Left, info.Work.Right - pixelWidth));
        var maxX = Math.Max(minX, info.Work.Right - pixelWidth - margin);
        var minY = Math.Min(info.Work.Top + margin, Math.Max(info.Work.Top, info.Work.Bottom - pixelHeight));
        var maxY = Math.Max(minY, info.Work.Bottom - pixelHeight - margin);

        var x = Math.Clamp(centerX - (pixelWidth / 2), minX, maxX);
        var y = Math.Clamp(centerY - (pixelHeight / 2), minY, maxY);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            _ = SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }
        else
        {
            window.Left = x / scale;
            window.Top = y / scale;
        }
    }

    public static void ForceForeground(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            _ = SetForegroundWindow(handle);
            _ = BringWindowToTop(handle);
        }

        _ = window.Activate();
    }

    public static void ApplySettingsWindowPlacement(
        Window window,
        SettingsWindowState? savedState,
        double defaultWidth,
        double defaultHeight)
    {
        if (savedState is not null)
        {
            var monitorWorkSize = GetNearestMonitorWorkSizeDips(savedState);
            var maxSavedWidth = Math.Max(window.MinWidth, monitorWorkSize.Width - 24);
            var maxSavedHeight = Math.Max(window.MinHeight, monitorWorkSize.Height - 24);
            var width = Math.Clamp(savedState.Width, window.MinWidth, maxSavedWidth);
            var height = Math.Clamp(savedState.Height, window.MinHeight, maxSavedHeight);

            var minLeft = SystemParameters.VirtualScreenLeft - width + 120;
            var maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 120;
            var minTop = SystemParameters.VirtualScreenTop;
            var maxTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80;

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Width = width;
            window.Height = height;

            if (savedState.Left >= minLeft && savedState.Left <= maxLeft &&
                savedState.Top >= minTop && savedState.Top <= maxTop)
            {
                window.Left = savedState.Left;
                window.Top = savedState.Top;
            }
            else
            {
                var fallbackWork = SystemParameters.WorkArea;
                window.Left = fallbackWork.Left + Math.Max(0, (fallbackWork.Width - width) / 2);
                window.Top = fallbackWork.Top + Math.Max(0, (fallbackWork.Height - height) / 2);
            }

            return;
        }

        var primaryWork = SystemParameters.WorkArea;
        var initialWidth = Math.Clamp(defaultWidth, window.MinWidth, Math.Max(window.MinWidth, primaryWork.Width - 24));
        var initialHeight = Math.Clamp(defaultHeight, window.MinHeight, Math.Max(window.MinHeight, primaryWork.Height - 24));

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = initialWidth;
        window.Height = initialHeight;
        window.Left = primaryWork.Left + Math.Max(0, (primaryWork.Width - initialWidth) / 2);
        window.Top = primaryWork.Top + Math.Max(0, (primaryWork.Height - initialHeight) / 2);
    }

    /// <summary>Work area height of the monitor hosting <paramref name="window"/>, in that monitor's DIPs.</summary>
    public static double GetMonitorWorkAreaHeightDips(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return SystemParameters.WorkArea.Height;
        }

        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return SystemParameters.WorkArea.Height;
        }

        var scale = GetMonitorDpi(monitor) / 96d;
        return (info.Work.Bottom - info.Work.Top) / scale;
    }

    /// <summary>Moves a grown window up just enough that its bottom edge stays inside the monitor work area.</summary>
    public static void KeepWindowBottomInWorkArea(Window window, double logicalHeight)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect))
        {
            return;
        }

        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        // The HWND may not be resized yet when SizeChanged fires, so derive the bottom from the new layout height.
        var pixelHeight = (int)Math.Round(logicalHeight * GetMonitorDpi(monitor) / 96d);
        if (rect.Top + pixelHeight <= info.Work.Bottom)
        {
            return;
        }

        var top = Math.Max(info.Work.Top, info.Work.Bottom - pixelHeight);
        if (top != rect.Top)
        {
            _ = SetWindowPos(handle, IntPtr.Zero, rect.Left, top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }
    }

    /// <summary>Work area of the monitor hosting <paramref name="window"/>, in the window's DIPs.</summary>
    public static Rect GetWorkAreaDips(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, MonitorDefaultToNearest), ref info))
        {
            return SystemParameters.WorkArea;
        }

        var dpi = VisualTreeHelper.GetDpi(window);
        return new Rect(
            info.Work.Left / dpi.DpiScaleX,
            info.Work.Top / dpi.DpiScaleY,
            (info.Work.Right - info.Work.Left) / dpi.DpiScaleX,
            (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY);
    }

    private static System.Windows.Size GetNearestMonitorWorkSizeDips(SettingsWindowState savedState)
    {
        var anchor = new NativePoint
        {
            X = (int)Math.Round(savedState.Left + (savedState.Width / 2)),
            Y = (int)Math.Round(savedState.Top + (savedState.Height / 2)),
        };

        var monitor = MonitorFromPoint(anchor, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return new System.Windows.Size(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        }

        var dpi = GetMonitorDpi(monitor);
        var scale = dpi / 96d;
        return new System.Windows.Size(
            (info.Work.Right - info.Work.Left) / scale,
            (info.Work.Bottom - info.Work.Top) / scale);
    }

    private static uint GetMonitorDpi(IntPtr monitor)
    {
        try
        {
            if (GetDpiForMonitor(monitor, EffectiveDpi, out var dpiX, out _) == 0 && dpiX > 0)
            {
                return dpiX;
            }
        }
        catch (DllNotFoundException)
        {
        }

        return 96u;
    }

    private static bool TryGetWindowCenter(long windowHandle, out NativePoint center)
    {
        center = default;
        if (windowHandle == 0)
        {
            return false;
        }

        var handle = new IntPtr(windowHandle);
        if (!IsWindow(handle) || !GetWindowRect(handle, out var rect))
        {
            return false;
        }

        center = new NativePoint
        {
            X = rect.Left + ((rect.Right - rect.Left) / 2),
            Y = rect.Top + ((rect.Bottom - rect.Top) / 2),
        };
        return true;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr window, out NativeRect rect);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BringWindowToTop(IntPtr window);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }
}
