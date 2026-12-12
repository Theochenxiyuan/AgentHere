using System.Runtime.InteropServices;
using System.Windows.Interop;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal enum HotkeyRegistrationStatusKind
{
    Disabled = 0,
    Registered = 1,
    Conflict = 2,
    InvalidGesture = 3,
    Failed = 4,
}

internal sealed record HotkeyRegistrationResult(
    bool IsEnabled,
    HotkeyRegistrationStatusKind Status,
    string? Gesture,
    int Win32ErrorCode);

internal sealed partial class GlobalHotkeyManager : IDisposable
{
    private const int HotkeyId = 0x4148; // "AH"
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private static readonly IntPtr HwndMessage = new(-3);

    private HwndSource? _hwndSource;
    private bool _isRegistered;
    private bool _isPaused;
    private bool _lastEnabled;
    private string? _lastGesture;
    private HotkeyRegistrationResult _lastResult = new(
        IsEnabled: false,
        Status: HotkeyRegistrationStatusKind.Disabled,
        Gesture: AppSettings.DefaultGlobalHotkeyGesture,
        Win32ErrorCode: 0);
    private bool _disposed;

    public event Action? HotkeyPressed;

    public HotkeyRegistrationResult CurrentStatus => _lastResult;

    public static HotkeyRegistrationStatusKind Probe(GlobalHotkeySpec gesture)
    {
        const int probeId = HotkeyId + 1;
        if (!RegisterHotKey(IntPtr.Zero, probeId, (uint)gesture.Modifiers | ModNoRepeat, gesture.VirtualKeyCode))
        {
            return Marshal.GetLastWin32Error() == ErrorHotkeyAlreadyRegistered
                ? HotkeyRegistrationStatusKind.Conflict
                : HotkeyRegistrationStatusKind.Failed;
        }

        return UnregisterHotKey(IntPtr.Zero, probeId)
            ? HotkeyRegistrationStatusKind.Registered
            : HotkeyRegistrationStatusKind.Failed;
    }

    public HotkeyRegistrationResult Apply(bool enabled, string? gesture)
    {
        if (_disposed)
        {
            return _lastResult;
        }

        _lastEnabled = enabled;
        _lastGesture = string.IsNullOrWhiteSpace(gesture)
            ? AppSettings.DefaultGlobalHotkeyGesture
            : gesture.Trim();

        UnregisterInternal();

        if (!enabled)
        {
            _lastResult = new HotkeyRegistrationResult(
                IsEnabled: false,
                Status: HotkeyRegistrationStatusKind.Disabled,
                Gesture: GlobalHotkeySpec.NormalizeGesture(_lastGesture),
                Win32ErrorCode: 0);
            return _lastResult;
        }

        if (!GlobalHotkeySpec.TryParse(_lastGesture, out var spec) || spec is null)
        {
            _lastResult = new HotkeyRegistrationResult(
                IsEnabled: true,
                Status: HotkeyRegistrationStatusKind.InvalidGesture,
                Gesture: _lastGesture,
                Win32ErrorCode: 0);
            return _lastResult;
        }

        if (_isPaused)
        {
            _lastResult = new HotkeyRegistrationResult(
                IsEnabled: true,
                Status: HotkeyRegistrationStatusKind.Registered,
                Gesture: spec.CanonicalString,
                Win32ErrorCode: 0);
            return _lastResult;
        }

        EnsureMessageWindow();
        if (_hwndSource is null || _hwndSource.Handle == IntPtr.Zero)
        {
            _lastResult = new HotkeyRegistrationResult(
                IsEnabled: true,
                Status: HotkeyRegistrationStatusKind.Failed,
                Gesture: spec.CanonicalString,
                Win32ErrorCode: 0);
            return _lastResult;
        }

        var ok = RegisterHotKey(
            _hwndSource.Handle,
            HotkeyId,
            (uint)spec.Modifiers | ModNoRepeat,
            spec.VirtualKeyCode);

        if (ok)
        {
            _isRegistered = true;
            _lastResult = new HotkeyRegistrationResult(
                IsEnabled: true,
                Status: HotkeyRegistrationStatusKind.Registered,
                Gesture: spec.CanonicalString,
                Win32ErrorCode: 0);
            return _lastResult;
        }

        var errorCode = Marshal.GetLastWin32Error();
        var status = errorCode == ErrorHotkeyAlreadyRegistered
            ? HotkeyRegistrationStatusKind.Conflict
            : HotkeyRegistrationStatusKind.Failed;

        _lastResult = new HotkeyRegistrationResult(
            IsEnabled: true,
            Status: status,
            Gesture: spec.CanonicalString,
            Win32ErrorCode: errorCode);
        return _lastResult;
    }

    public void SetPaused(bool paused)
    {
        if (_disposed || _isPaused == paused)
        {
            return;
        }

        _isPaused = paused;
        if (paused)
        {
            UnregisterInternal();
        }
        else
        {
            _ = Apply(_lastEnabled, _lastGesture);
        }
    }

    public void Unregister()
    {
        _lastEnabled = false;
        UnregisterInternal();
        _lastResult = new HotkeyRegistrationResult(
            IsEnabled: false,
            Status: HotkeyRegistrationStatusKind.Disabled,
            Gesture: GlobalHotkeySpec.NormalizeGesture(_lastGesture),
            Win32ErrorCode: 0);
    }

    private void EnsureMessageWindow()
    {
        if (_hwndSource is not null)
        {
            return;
        }

        var parameters = new HwndSourceParameters("AgentHere.GlobalHotkeyHost")
        {
            ParentWindow = HwndMessage,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId && !_isPaused)
        {
            handled = true;
            HotkeyPressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    private void UnregisterInternal()
    {
        if (_isRegistered && _hwndSource is not null && _hwndSource.Handle != IntPtr.Zero)
        {
            _ = UnregisterHotKey(_hwndSource.Handle, HotkeyId);
        }

        _isRegistered = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterInternal();
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr hWnd, int id);
}
