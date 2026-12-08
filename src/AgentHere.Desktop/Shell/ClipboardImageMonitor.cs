using System.Runtime.InteropServices;
using System.Windows.Interop;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Shell;

internal sealed record ClipboardImageCandidate(ClipboardImage Image, string Fingerprint, ClipboardImageOffer Offer);

/// <summary>
/// Listens for clipboard changes in the background and remembers when another app copied an image.
/// Only formats, times, and sequence numbers are recorded; image content is read when the launcher asks for it.
/// </summary>
internal sealed partial class ClipboardImageMonitor : IDisposable
{
    private const int WmClipboardUpdate = 0x031D;
    private const uint CfBitmap = 2;
    private const uint CfDib = 8;
    private const uint CfUnicodeText = 13;
    private const uint CfHdrop = 15;
    private const uint CfDibV5 = 17;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly ClipboardImageTracker _tracker = new();
    private readonly uint _pngFormat = RegisterClipboardFormatW("PNG");
    private HwndSource? _hwndSource;
    private bool _isListening;
    private int _suppressDepth;
    private bool _disposed;

    /// <summary>Raised on the UI thread when another app copies an image.</summary>
    public event Action? ImageCopied;

    /// <summary>Raised on the UI thread when the clipboard changes to content without a standalone image.</summary>
    public event Action? ClipboardImageCleared;

    public void SetEnabled(bool enabled)
    {
        if (_disposed || enabled == _isListening)
        {
            return;
        }

        if (!enabled)
        {
            StopListening();
            return;
        }

        EnsureMessageWindow();
        if (_hwndSource is null || _hwndSource.Handle == IntPtr.Zero)
        {
            return;
        }

        _tracker.Start(GetClipboardSequenceNumber());
        _isListening = AddClipboardFormatListener(_hwndSource.Handle);
    }

    /// <summary>
    /// While the scope is open, clipboard changes come from this app's own copy-and-restore of selected text,
    /// so they never count as newly copied images.
    /// </summary>
    public IDisposable SuppressExternalChanges()
    {
        _suppressDepth++;
        return new SuppressionScope(this);
    }

    /// <summary>
    /// Reads the latest copied image when <paramref name="decide"/> offers it for its copy time.
    /// Each image is offered once; images the user already attached, pasted, or dismissed are skipped.
    /// </summary>
    public ClipboardImageCandidate? TryTakeOffer(Func<DateTimeOffset, ClipboardImageOffer> decide)
    {
        if (!_isListening)
        {
            return null;
        }

        // The update message for a change made just before the launcher showed may still be queued.
        _ = ProcessCurrentClipboard();
        var sequence = GetClipboardSequenceNumber();
        if (_tracker.GetCurrent(sequence) is not { WasOffered: false } record ||
            _tracker.IsHandled(record.Fingerprint))
        {
            return null;
        }

        var offer = decide(record.CopiedAt);
        if (offer == ClipboardImageOffer.None)
        {
            return null;
        }

        var attachment = ReadAttachment();
        var currentSequence = GetClipboardSequenceNumber();
        _tracker.MarkOffered(currentSequence);
        if (attachment is not { Kind: ClipboardAttachmentKind.Image, Image: { } image })
        {
            return null;
        }

        var fingerprint = ClipboardImageTracker.ComputeFingerprint(image.PngBytes);
        _tracker.RememberFingerprint(currentSequence, fingerprint);
        return _tracker.IsHandled(fingerprint) ? null : new ClipboardImageCandidate(image, fingerprint, offer);
    }

    /// <summary>Reads the clipboard for a paste without mistaking the read for a new copy.</summary>
    public ClipboardAttachment ReadAttachment()
    {
        if (_isListening)
        {
            _ = ProcessCurrentClipboard();
        }

        var before = GetClipboardSequenceNumber();
        var attachment = ClipboardAttachmentReader.Read();
        _tracker.OnOwnRead(before, GetClipboardSequenceNumber());
        return attachment;
    }

    public void MarkHandled(string fingerprint) => _tracker.MarkHandled(fingerprint);

    private void EnsureMessageWindow()
    {
        if (_hwndSource is not null)
        {
            return;
        }

        var parameters = new HwndSourceParameters("AgentHere.ClipboardImageListener")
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
        if (msg == WmClipboardUpdate && _isListening)
        {
            handled = true;
            if (ProcessCurrentClipboard())
            {
                ImageCopied?.Invoke();
            }
            else if (_suppressDepth == 0 && !HasStandaloneImage())
            {
                ClipboardImageCleared?.Invoke();
            }
        }

        return IntPtr.Zero;
    }

    /// <returns>True when the clipboard now holds an image another app just copied.</returns>
    private bool ProcessCurrentClipboard()
    {
        var sequence = GetClipboardSequenceNumber();
        var isOwnWrite = _suppressDepth > 0 || IsOwnedByThisProcess();
        return _tracker.OnClipboardChanged(sequence, HasStandaloneImage(), isOwnWrite, DateTimeOffset.Now);
    }

    /// <summary>Matches what a paste turns into an image capsule: an image without text or copied files.</summary>
    private bool HasStandaloneImage()
    {
        if (IsClipboardFormatAvailable(CfUnicodeText) || IsClipboardFormatAvailable(CfHdrop))
        {
            return false;
        }

        return (_pngFormat != 0 && IsClipboardFormatAvailable(_pngFormat)) ||
               IsClipboardFormatAvailable(CfBitmap) ||
               IsClipboardFormatAvailable(CfDib) ||
               IsClipboardFormatAvailable(CfDibV5);
    }

    private static bool IsOwnedByThisProcess()
    {
        var owner = GetClipboardOwner();
        if (owner == IntPtr.Zero)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(owner, out var processId);
        return processId == (uint)Environment.ProcessId;
    }

    private void StopListening()
    {
        if (_isListening && _hwndSource is not null && _hwndSource.Handle != IntPtr.Zero)
        {
            _ = RemoveClipboardFormatListener(_hwndSource.Handle);
        }

        _isListening = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopListening();
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }

    private sealed class SuppressionScope(ClipboardImageMonitor owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner._suppressDepth--;
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AddClipboardFormatListener(IntPtr hwnd);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveClipboardFormatListener(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetClipboardOwner();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string lpszFormat);
}
