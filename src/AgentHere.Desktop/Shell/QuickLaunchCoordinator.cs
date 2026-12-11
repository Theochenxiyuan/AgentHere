using System.IO;
using System.Windows.Threading;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.UI;

namespace AgentHere.Desktop.Shell;

internal sealed class QuickLaunchCoordinator : IDisposable
{
    private readonly PromptLauncherWindow _launcherWindow;
    private readonly Dispatcher _dispatcher;
    private readonly Func<LauncherConfigSnapshot?> _getConfig;
    private readonly Action<string?> _updateTrayHotkeyHint;
    private readonly GlobalHotkeyManager _globalHotkeyManager;
    private readonly ClipboardImageMonitor? _clipboardImageMonitor;
    private long _quickLaunchSequence;

    public QuickLaunchCoordinator(
        PromptLauncherWindow launcherWindow,
        Dispatcher dispatcher,
        Func<LauncherConfigSnapshot?> getConfig,
        Action<string?> updateTrayHotkeyHint,
        ClipboardImageMonitor? clipboardImageMonitor = null)
    {
        _launcherWindow = launcherWindow;
        _dispatcher = dispatcher;
        _getConfig = getConfig;
        _updateTrayHotkeyHint = updateTrayHotkeyHint;
        _clipboardImageMonitor = clipboardImageMonitor;
        _globalHotkeyManager = new GlobalHotkeyManager();
        _globalHotkeyManager.HotkeyPressed += () => _ = HandleGlobalHotkeyPressedAsync();
    }

    public HotkeyRegistrationResult CurrentHotkeyStatus => _globalHotkeyManager.CurrentStatus;

    public void SetHotkeyPaused(bool paused) => _globalHotkeyManager.SetPaused(paused);

    public void TriggerQuickLaunch(string? capturedDirectory, CapturedSelectionText? capturedSelection = null)
    {
        TriggerQuickLaunch(
            capturedDirectory: capturedDirectory,
            capturedSelection: capturedSelection,
            capturedFiles: null,
            sessionId: Interlocked.Increment(ref _quickLaunchSequence));
    }

    /// <summary>Shows a validated Quick Launch request, such as one built from the command line.</summary>
    public void TriggerQuickLaunch(ExplorerActivationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var capturedDirectory = string.Equals(
            request.InvocationKind,
            QuickLaunchInvocationKinds.Fallback,
            StringComparison.OrdinalIgnoreCase)
            ? null
            : request.WorkingDirectory;
        var capturedFiles = request.SelectedPaths.Count > 0
            ? new CapturedFileSelection(request.SelectedPaths, request.TotalSelectedCount ?? request.SelectedPaths.Count)
            : null;

        TriggerQuickLaunch(
            capturedDirectory: capturedDirectory,
            capturedSelection: null,
            sessionId: Interlocked.Increment(ref _quickLaunchSequence),
            capturedFiles: capturedFiles,
            prefill: request.Prefill);
    }

    public HotkeyRegistrationResult SyncGlobalHotkey(AppSettings settings)
    {
        var result = _globalHotkeyManager.Apply(settings.GlobalHotkeyEnabled, settings.GlobalHotkeyGesture);
        var hint = result.Status == HotkeyRegistrationStatusKind.Registered && !string.IsNullOrWhiteSpace(result.Gesture)
            ? GlobalHotkeySpec.FormatDisplay(result.Gesture)
            : null;
        _updateTrayHotkeyHint(hint);
        return result;
    }

    public static string?[] GetAmbientLaunchDirectories()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windowsApps = string.IsNullOrWhiteSpace(localAppData)
            ? null
            : Path.Combine(localAppData, "Microsoft", "WindowsApps");

        return
        [
            AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            windowsApps,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Path.GetTempPath(),
        ];
    }

    /// <summary>
    /// Builds the Quick Launch request for <c>agenthere</c> / Send to arguments; paths resolve against
    /// <paramref name="processCurrentDirectory"/>, so this runs in the process that received them.
    /// </summary>
    public static ExplorerActivationRequest CreateCommandLineRequest(
        CommandLineLaunchOptions options,
        string? processCurrentDirectory)
    {
        var plan = CommandLineLaunchResolver.Resolve(
            options,
            processCurrentDirectory,
            GetAmbientLaunchDirectories());
        return CommandLineLaunchResolver.CreateRequest(plan, fallbackDirectory: ScratchWorkspace.DirectoryPath);
    }

    public void Dispose() => _globalHotkeyManager.Dispose();

    private void TriggerQuickLaunch(
        string? capturedDirectory,
        CapturedSelectionText? capturedSelection,
        long sessionId,
        CapturedFileSelection? capturedFiles = null,
        LaunchPrefill? prefill = null)
    {
        var config = _getConfig();
        if (config is null)
        {
            return;
        }

        _launcherWindow.ShowQuickLaunch(new QuickLaunchContext(
            CapturedDirectory: capturedDirectory,
            ConfiguredDefaultDirectory: config.Settings.QuickLaunchDefaultDirectory,
            CapturedSelection: capturedSelection,
            CapturedFiles: capturedFiles,
            SessionId: sessionId,
            Prefill: prefill));
    }

    private async Task HandleGlobalHotkeyPressedAsync()
    {
        var config = _getConfig();
        if (config is null)
        {
            return;
        }

        if (_launcherWindow.IsVisible && _launcherWindow.IsActive)
        {
            _launcherWindow.HideFromHotkey();
            return;
        }

        var foregroundSnapshot = SelectedTextCaptureService.CaptureForegroundSnapshot();
        var shellContext = ForegroundShellContextResolver.TryCapture(
            foregroundSnapshot.WindowHandle,
            captureSelection: config.Settings.CaptureFileSelectionOnHotkey);
        var capturedExplorerDir = shellContext?.FolderPath;
        var sessionId = Interlocked.Increment(ref _quickLaunchSequence);

        if (shellContext?.Selection is { } capturedFiles)
        {
            TriggerQuickLaunch(capturedExplorerDir, capturedSelection: null, sessionId: sessionId, capturedFiles: capturedFiles);
            return;
        }

        if (!config.Settings.CaptureSelectionOnHotkey ||
            foregroundSnapshot.WindowHandle == IntPtr.Zero ||
            foregroundSnapshot.IsOwnProcess)
        {
            TriggerQuickLaunch(capturedExplorerDir, capturedSelection: null, sessionId: sessionId);
            return;
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(450));
        var uiaTask = SelectedTextCaptureService.TryReadSelectionViaUiaAsync(foregroundSnapshot, cts.Token);
        var completed = await Task.WhenAny(uiaTask, Task.Delay(150, cts.Token));

        if (completed == uiaTask)
        {
            var uiaResult = await uiaTask;
            if (uiaResult.IsPasswordField)
            {
                TriggerQuickLaunch(capturedExplorerDir, capturedSelection: null, sessionId: sessionId);
                return;
            }

            var capturedFromUia = SelectionCapturePolicy.NormalizeAndClamp(uiaResult.RawText);
            if (capturedFromUia is not null)
            {
                TriggerQuickLaunch(capturedExplorerDir, capturedFromUia, sessionId);
                return;
            }

            if ((_getConfig() ?? config).Settings.AllowClipboardFallbackOnHotkey)
            {
                string? rawFallback;
                using (_clipboardImageMonitor?.SuppressExternalChanges())
                {
                    rawFallback = await SelectedTextCaptureService.TryReadSelectionViaClipboardFallbackAsync(
                        foregroundSnapshot,
                        _dispatcher,
                        cts.Token);
                }

                var capturedFallback = SelectionCapturePolicy.NormalizeAndClamp(rawFallback);
                TriggerQuickLaunch(capturedExplorerDir, capturedFallback, sessionId);
                return;
            }

            TriggerQuickLaunch(capturedExplorerDir, capturedSelection: null, sessionId: sessionId);
            return;
        }

        // UIA did not finish within 150ms: show launcher immediately without blocking user input
        TriggerQuickLaunch(capturedExplorerDir, capturedSelection: null, sessionId: sessionId);

        try
        {
            var remainingWait = await Task.WhenAny(uiaTask, Task.Delay(250, cts.Token));
            if (remainingWait == uiaTask)
            {
                var lateResult = await uiaTask;
                if (!lateResult.IsPasswordField)
                {
                    var captured = SelectionCapturePolicy.NormalizeAndClamp(lateResult.RawText);
                    if (captured is not null)
                    {
                        _ = _dispatcher.InvokeAsync(() =>
                            _launcherWindow.TryAttachCapturedSelection(sessionId, captured));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
