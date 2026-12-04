using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Shell;

internal sealed record ForegroundWindowSnapshot(
    IntPtr WindowHandle,
    int ProcessId,
    string? ProcessName,
    string? WindowClassName,
    bool IsOwnProcess);

internal sealed record UiaSelectionResult(
    string? RawText,
    bool IsPasswordField,
    bool Completed);

internal static partial class SelectedTextCaptureService
{
    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12; // Alt
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const ushort VkC = 0x43;

    public static ForegroundWindowSnapshot CaptureForegroundSnapshot()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return new ForegroundWindowSnapshot(IntPtr.Zero, 0, null, null, IsOwnProcess: false);
        }

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        var processId = unchecked((int)pid);
        var ownProcessId = Environment.ProcessId;
        var isOwnProcess = processId == ownProcessId;

        string? processName = null;
        if (processId > 0)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                processName = process.ProcessName;
            }
            catch
            {
            }
        }

        var className = GetWindowClassName(hwnd);

        return new ForegroundWindowSnapshot(
            WindowHandle: hwnd,
            ProcessId: processId,
            ProcessName: processName,
            WindowClassName: className,
            IsOwnProcess: isOwnProcess);
    }

    public static Task<UiaSelectionResult> TryReadSelectionViaUiaAsync(
        ForegroundWindowSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (snapshot.WindowHandle == IntPtr.Zero || snapshot.IsOwnProcess || snapshot.ProcessId <= 0)
        {
            return Task.FromResult(new UiaSelectionResult(null, IsPasswordField: false, Completed: true));
        }

        return Task.Run(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new UiaSelectionResult(null, IsPasswordField: false, Completed: false);
            }

            try
            {
                var focused = AutomationElement.FocusedElement;
                if (focused is null)
                {
                    return new UiaSelectionResult(null, IsPasswordField: false, Completed: true);
                }

                var current = focused;
                var walker = TreeWalker.RawViewWalker;
                for (var depth = 0; depth < 3 && current is not null; depth++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return new UiaSelectionResult(null, IsPasswordField: false, Completed: false);
                    }

                    int elementPid;
                    bool isPassword;
                    try
                    {
                        elementPid = current.Current.ProcessId;
                        isPassword = current.Current.IsPassword;
                    }
                    catch
                    {
                        return new UiaSelectionResult(null, IsPasswordField: false, Completed: true);
                    }

                    if (elementPid != snapshot.ProcessId)
                    {
                        break;
                    }

                    if (isPassword)
                    {
                        return new UiaSelectionResult(null, IsPasswordField: true, Completed: true);
                    }

                    if (current.TryGetCurrentPattern(TextPattern.Pattern, out var patternObj) &&
                        patternObj is TextPattern textPattern)
                    {
                        var ranges = textPattern.GetSelection();
                        if (ranges is { Length: > 0 })
                        {
                            var chunks = new List<string>(ranges.Length);
                            var budget = SelectionCapturePolicy.MaxSelectedTextLength + 1;
                            foreach (var range in ranges)
                            {
                                if (budget <= 0)
                                {
                                    break;
                                }

                                var part = range.GetText(budget);
                                if (!string.IsNullOrEmpty(part))
                                {
                                    chunks.Add(part);
                                    budget -= part.Length;
                                }
                            }

                            var joined = string.Concat(chunks);
                            return new UiaSelectionResult(
                                string.IsNullOrWhiteSpace(joined) ? null : joined,
                                IsPasswordField: false,
                                Completed: true);
                        }

                        return new UiaSelectionResult(null, IsPasswordField: false, Completed: true);
                    }

                    current = walker.GetParent(current);
                }
            }
            catch
            {
            }

            return new UiaSelectionResult(null, IsPasswordField: false, Completed: true);
        }, cancellationToken);
    }

    public static async Task<string?> TryReadSelectionViaClipboardFallbackAsync(
        ForegroundWindowSnapshot snapshot,
        Dispatcher uiDispatcher,
        CancellationToken cancellationToken)
    {
        if (snapshot.WindowHandle == IntPtr.Zero ||
            snapshot.IsOwnProcess ||
            SelectionCapturePolicy.IsClipboardFallbackBlocked(snapshot.ProcessName, snapshot.WindowClassName) ||
            GetForegroundWindow() != snapshot.WindowHandle)
        {
            return null;
        }

        ClipboardBackup? backup = null;
        var initialSeq = GetClipboardSequenceNumber();
        var sentCopy = false;

        try
        {
            backup = await uiDispatcher.InvokeAsync(CaptureClipboardBackup);
            if (cancellationToken.IsCancellationRequested || GetForegroundWindow() != snapshot.WindowHandle)
            {
                return null;
            }

            sentCopy = SendSafeCtrlC();
            if (!sentCopy)
            {
                return null;
            }

            const int pollIntervalMs = 15;
            const int maxWaitMs = 180;
            var elapsed = 0;
            var sequenceChanged = false;

            while (elapsed < maxWaitMs && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(pollIntervalMs, cancellationToken);
                elapsed += pollIntervalMs;

                if (GetClipboardSequenceNumber() != initialSeq)
                {
                    sequenceChanged = true;
                    break;
                }
            }

            if (!sequenceChanged || cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            var copiedText = await uiDispatcher.InvokeAsync(TryReadClipboardUnicodeText);
            return string.IsNullOrWhiteSpace(copiedText) ? null : copiedText;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (backup is not null && (sentCopy || GetClipboardSequenceNumber() != initialSeq))
            {
                try
                {
                    await uiDispatcher.InvokeAsync(() => RestoreClipboardBackup(backup));
                }
                catch
                {
                }
            }
        }
    }

    private static ClipboardBackup CaptureClipboardBackup()
    {
        var snapshot = new Dictionary<string, object>(StringComparer.Ordinal);
        var hadContent = false;

        try
        {
            var dataObject = System.Windows.Clipboard.GetDataObject();
            if (dataObject is not null)
            {
                var formats = new[]
                {
                    System.Windows.DataFormats.UnicodeText,
                    System.Windows.DataFormats.Text,
                    System.Windows.DataFormats.Rtf,
                    System.Windows.DataFormats.Html,
                    System.Windows.DataFormats.FileDrop,
                    System.Windows.DataFormats.Bitmap,
                };

                foreach (var format in formats)
                {
                    try
                    {
                        if (dataObject.GetDataPresent(format, autoConvert: false))
                        {
                            var value = dataObject.GetData(format, autoConvert: false);
                            if (value is not null)
                            {
                                snapshot[format] = value;
                                hadContent = true;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch
        {
        }

        return new ClipboardBackup(hadContent, snapshot);
    }

    private static void RestoreClipboardBackup(ClipboardBackup backup)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!backup.HadContent || backup.Formats.Count == 0)
                {
                    System.Windows.Clipboard.Clear();
                    return;
                }

                var restored = new System.Windows.DataObject();
                foreach (var (format, data) in backup.Formats)
                {
                    try
                    {
                        restored.SetData(format, data, autoConvert: false);
                    }
                    catch
                    {
                    }
                }

                System.Windows.Clipboard.SetDataObject(restored, copy: true);
                return;
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(20);
            }
            catch
            {
                return;
            }
        }
    }

    private static string? TryReadClipboardUnicodeText()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText))
                {
                    return System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText);
                }

                return null;
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(15);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static bool SendSafeCtrlC()
    {
        var inputs = new List<NativeInput>(8);

        if (IsKeyPressed(VkMenu))
        {
            inputs.Add(CreateKeyInput(VkMenu, isKeyUp: true));
        }

        if (IsKeyPressed(VkShift))
        {
            inputs.Add(CreateKeyInput(VkShift, isKeyUp: true));
        }

        if (IsKeyPressed(VkLWin))
        {
            inputs.Add(CreateKeyInput(VkLWin, isKeyUp: true));
        }

        if (IsKeyPressed(VkRWin))
        {
            inputs.Add(CreateKeyInput(VkRWin, isKeyUp: true));
        }

        inputs.Add(CreateKeyInput(VkControl, isKeyUp: false));
        inputs.Add(CreateKeyInput(VkC, isKeyUp: false));
        inputs.Add(CreateKeyInput(VkC, isKeyUp: true));
        inputs.Add(CreateKeyInput(VkControl, isKeyUp: true));

        var array = inputs.ToArray();
        var sent = SendInput((uint)array.Length, array, Marshal.SizeOf<NativeInput>());
        return sent == array.Length;
    }

    private static bool IsKeyPressed(ushort virtualKey) =>
        (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static NativeInput CreateKeyInput(ushort vk, bool isKeyUp) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion
        {
            Keyboard = new KeyboardInput
            {
                VirtualKey = vk,
                ScanCode = 0,
                Flags = isKeyUp ? KeyEventFKeyUp : 0u,
                Time = 0,
                ExtraInfo = IntPtr.Zero,
            },
        },
    };

    private sealed record ClipboardBackup(
        bool HadContent,
        Dictionary<string, object> Formats);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private static unsafe string? GetWindowClassName(IntPtr hwnd)
    {
        var buffer = stackalloc char[256];
        var len = GetClassNameW(hwnd, buffer, 256);
        return len > 0 ? new string(buffer, 0, len) : null;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static unsafe partial int GetClassNameW(IntPtr hWnd, char* lpClassName, int nMaxCount);

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vKey);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint SendInput(uint cInputs, [In] NativeInput[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }
}
