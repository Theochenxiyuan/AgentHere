using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace AgentHere.Desktop.Shell;

internal static partial class UiDeferral
{
    /// <summary>
    /// Runs <paramref name="action"/> after a window hidden in the current handler has left the screen.
    /// </summary>
    /// <remarks>
    /// A hidden window stays on screen until DWM composes the next frame, so heavy synchronous work queued
    /// right after <c>Hide()</c> (such as building the settings window) leaves the stale menu visible.
    /// </remarks>
    public static void RunAfterHide(Dispatcher dispatcher, Action action) =>
        _ = dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () =>
            {
                _ = DwmFlush();
                action();
            });

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
}
