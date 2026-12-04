using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Activation;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI;

namespace AgentHere.Desktop;

public partial class App : System.Windows.Application
{
    private const string InstanceMutexName = "Local\\AgentHere.Desktop.v1";

    private Mutex? _instanceMutex;
    private ActivationPipeServer? _activationServer;
    private GlobalHotkeyManager? _globalHotkeyManager;
    private long _quickLaunchSequence;
    private TrayIconController? _trayIcon;
    private PromptLauncherWindow? _launcherWindow;
    private SettingsWindow? _settingsWindow;
    private LauncherConfigStore? _configStore;
    private LauncherConfigSnapshot? _config;
    private TargetProber? _targetProber;
    private TerminalHostProber? _terminalHostProber;
    private TerminalLauncher? _terminalLauncher;
    private HerdrTerminalLauncher? _herdrTerminalLauncher;
    private KeroTerminalLauncher? _keroTerminalLauncher;
    private OpenCodeDesktopLauncher? _openCodeDesktopLauncher;
    private OpenChamberDesktopLauncher? _openChamberDesktopLauncher;
    private DesktopDeepLinkLauncher? _desktopDeepLinkLauncher;
    private TargetModelDiscoveryService? _modelDiscoveryService;
    private ThemeManager? _themeManager;
    private LanguageManager? _languageManager;
    private UiScaleManager? _uiScaleManager;

    protected override void OnStartup(StartupEventArgs e)
    {
        ProcessEnvironmentBootstrap.EnsureWindowsDirectoryEnvironment();
        base.OnStartup(e);

        var startInBackground = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        var initialSettingsTabIndex = TryParseOpenSettingsTabIndex(e.Args);
        var repairResultPath = TryParseFlagValue(e.Args, "--explorer-repair-result=");
        var explicitDirectoryArg = TryParseDirectDirectoryArgument(e.Args);

        ExplorerActivationRequest? initialActivation;
        try
        {
            initialActivation = ActivationFileStore.ReadFromArguments(e.Args);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            WriteLocalLog("activation-file-error.log", exception.ToString());
            Shutdown(-1);
            return;
        }

        var directLaunchDir = initialActivation is null && !startInBackground
            ? WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
                explicitDirectoryArgument: explicitDirectoryArg,
                processCurrentDirectory: Environment.CurrentDirectory,
                ambientDirectories: GetAmbientLaunchDirectories())
            : null;

        _instanceMutex = new Mutex(true, InstanceMutexName, out var ownsMutex);
        if (!ownsMutex)
        {
            var activationToForward = initialActivation;
            if (activationToForward is null && !startInBackground)
            {
                activationToForward = CreateQuickLaunchRequest(directLaunchDir);
            }

            if (activationToForward is not null &&
                !ActivationPipeClient.TrySend(activationToForward, TimeSpan.FromSeconds(2)))
            {
                WriteLocalLog("activation-forward-error.log", "Existing instance did not accept activation request within timeout.");
            }

            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            WriteLocalLog("unhandled-exception.log", args.Exception.ToString());
            _launcherWindow?.ShowError(Loc.Format("Str_App_UnhandledException", args.Exception.Message));
            args.Handled = true;
        };

        try
        {
            _languageManager = new LanguageManager();
            _languageManager.ApplyMode(AppLanguageModes.System);

            var shimResolver = new WindowsCommandShimResolver();
            var protocolLocator = new WindowsProtocolCommandLocator();
            _targetProber = new TargetProber(shimResolver, shimResolver.CommandEnvironment, protocolLocator);
            _terminalHostProber = new TerminalHostProber(shimResolver);
            _configStore = new LauncherConfigStore(shimResolver: shimResolver, protocolLocator: protocolLocator);
            _terminalLauncher = new TerminalLauncher(shimResolver, _terminalHostProber);
            _herdrTerminalLauncher = new HerdrTerminalLauncher(_terminalHostProber, shimResolver);
            _keroTerminalLauncher = new KeroTerminalLauncher(_terminalHostProber, shimResolver);
            _openCodeDesktopLauncher = new OpenCodeDesktopLauncher(_targetProber);
            _openChamberDesktopLauncher = new OpenChamberDesktopLauncher(_targetProber);
            _desktopDeepLinkLauncher = new DesktopDeepLinkLauncher(_targetProber);
            _modelDiscoveryService = new TargetModelDiscoveryService(shimResolver);
            _config = _configStore.Load();

            _languageManager.ApplyMode(_config.Settings.Language);

            _themeManager = new ThemeManager();
            _themeManager.ApplyMode(_config.Settings.ThemeMode);

            _uiScaleManager = new UiScaleManager();
            _uiScaleManager.Apply(_config.Settings.UiScale);

            AutoStartRegistration.Sync(_config.Settings.AutoStart);
            ContextMenuTitleRegistration.Sync(_config.Settings.ContextMenuTitle);

            _launcherWindow = new PromptLauncherWindow(
                themeManager: _themeManager,
                languageManager: _languageManager,
                onLaunch: HandleLaunchAsync,
                onTargetChanged: HandleTargetChanged,
                onModelChanged: HandleModelChanged,
                onLaunchModeChanged: HandleLaunchModeChanged,
                onWorkingDirectoryChanged: dir => RecentDirectoryStore.Record(dir),
                onOpenSettings: OpenSettingsWindow,
                onExitApp: ExitApplication);
            _launcherWindow.ApplyConfig(_config);
            _launcherWindow.PrewarmHidden();

            _trayIcon = new TrayIconController(
                themeManager: _themeManager,
                uiScaleManager: _uiScaleManager,
                onOpenSettings: OpenSettingsWindow,
                onExit: ExitApplication,
                onActivateQuickLaunch: () => TriggerQuickLaunch(
                    capturedDirectory: null,
                    capturedSelection: null,
                    sessionId: Interlocked.Increment(ref _quickLaunchSequence)));
            _trayIcon.SetVisible(_config.Settings.ShowTrayIcon);

            _globalHotkeyManager = new GlobalHotkeyManager();
            _globalHotkeyManager.HotkeyPressed += () => _ = HandleGlobalHotkeyPressedAsync();
            SyncGlobalHotkey(_config.Settings);

            _activationServer = new ActivationPipeServer(
                request => _ = Dispatcher.InvokeAsync(() => ShowExplorerActivation(request)),
                exception => WriteLocalLog("activation-pipe-error.log", exception.ToString()));
            _activationServer.Start();

            if (initialActivation is not null)
            {
                ShowExplorerActivation(initialActivation);
            }
            else if (!startInBackground && !initialSettingsTabIndex.HasValue)
            {
                TriggerQuickLaunch(
                    capturedDirectory: directLaunchDir,
                    capturedSelection: null,
                    sessionId: Interlocked.Increment(ref _quickLaunchSequence));
            }

            if (initialSettingsTabIndex.HasValue || !string.IsNullOrWhiteSpace(repairResultPath))
            {
                var repairResult = ExplorerIntegrationService.TryConsumeDetachedRepairResult(repairResultPath);
                OpenSettingsWindow(
                    initialSettingsTabIndex ?? (repairResult is not null ? 5 : 0),
                    repairResult);
            }
        }
        catch (Exception exception)
        {
            WriteLocalLog("startup-error.log", exception.ToString());
            System.Windows.MessageBox.Show(
                Loc.Format("Str_App_StartupFailed", exception.Message),
                "AgentHere",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _globalHotkeyManager?.Dispose();
        _activationServer?.Dispose();
        _trayIcon?.Dispose();
        _settingsWindow?.Close();
        if (_launcherWindow is not null)
        {
            _launcherWindow.AllowClose = true;
            _launcherWindow.Close();
        }

        _instanceMutex?.Dispose();
        _openCodeDesktopLauncher?.Dispose();
        _openChamberDesktopLauncher?.Dispose();
        _modelDiscoveryService?.Dispose();
        _themeManager?.Dispose();
        base.OnExit(e);
    }

    private async Task HandleLaunchAsync(TargetProfile target, InvocationPayload payload)
    {
        if (_config is null)
        {
            return;
        }

        var capabilities = target.GetLaunchCapabilities(payload.CliLaunchModeId);
        var effectivePayload = capabilities.SupportsAutoSend
            ? payload
            : payload with { Mode = LaunchMode.OpenAgent };

        if (effectivePayload.Mode == LaunchMode.OpenAgent && !capabilities.SupportsPrefillOnOpen)
        {
            var composedPrompt = PromptComposer.Compose(
                effectivePayload.Cwd,
                effectivePayload.SelectedPaths,
                effectivePayload.Prompt,
                _config.Templates,
                effectivePayload.SelectedText);
            if (!string.IsNullOrWhiteSpace(composedPrompt))
            {
                TryCopyTextToClipboard(composedPrompt);
            }
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(effectivePayload.Cwd) && Directory.Exists(effectivePayload.Cwd))
            {
                RecentDirectoryStore.Record(effectivePayload.Cwd);
            }

            if (string.Equals(target.Transport, TargetTransports.OpenCodeDesktop, StringComparison.OrdinalIgnoreCase))
            {
                if (_openCodeDesktopLauncher is not null)
                {
                    await _openCodeDesktopLauncher.LaunchAsync(target, effectivePayload, _config.Templates);
                }

                return;
            }

            if (string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase))
            {
                if (_openChamberDesktopLauncher is not null)
                {
                    await _openChamberDesktopLauncher.LaunchAsync(target, effectivePayload, _config.Templates);
                }

                return;
            }

            if (string.Equals(target.Transport, TargetTransports.DesktopDeepLink, StringComparison.OrdinalIgnoreCase))
            {
                _desktopDeepLinkLauncher?.Launch(target, effectivePayload, _config.Templates);
                return;
            }

            if (string.Equals(
                    TerminalHostModes.Normalize(_config.Settings.TerminalHostMode),
                    TerminalHostModes.AgentEnvironment,
                    StringComparison.OrdinalIgnoreCase))
            {
                var agentEnv = AgentTerminalEnvironments.Normalize(_config.Settings.AgentTerminalEnvironment);
                if (string.Equals(agentEnv, AgentTerminalEnvironments.Kero, StringComparison.OrdinalIgnoreCase))
                {
                    if (_keroTerminalLauncher is not null)
                    {
                        await _keroTerminalLauncher.LaunchAsync(
                            target,
                            effectivePayload,
                            _config.Templates,
                            _config.Settings,
                            _languageManager?.EffectiveLanguage);
                    }

                    return;
                }

                if (_herdrTerminalLauncher is not null)
                {
                    await _herdrTerminalLauncher.LaunchAsync(
                        target,
                        effectivePayload,
                        _config.Templates,
                        _config.Settings,
                        _languageManager?.EffectiveLanguage);
                }

                return;
            }

            _terminalLauncher?.Launch(
                target,
                effectivePayload,
                _config.Templates,
                _config.Settings,
                _languageManager?.EffectiveLanguage);
        }
        catch (Exception exception)
        {
            AppLogStore.AppendTimestampedError("launch-errors.log", target.Id, exception);
            throw;
        }
    }

    private static void TryCopyTextToClipboard(string text)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return;
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(20);
            }
            catch (ExternalException)
            {
                return;
            }
        }
    }

    private void HandleTargetChanged(LauncherEntryKind entryKind, string targetId)
    {
        if (_configStore is null || _config is null)
        {
            return;
        }

        var updatedSettings = entryKind == LauncherEntryKind.QuickLaunch
            ? _config.Settings with { LastQuickLaunchTargetId = targetId }
            : _config.Settings with { LastTargetId = targetId };
        _config = _config with { Settings = updatedSettings };
        SaveSettingsSafe(updatedSettings);
    }

    private void ShowExplorerActivation(ExplorerActivationRequest request)
    {
        if (_launcherWindow is null)
        {
            return;
        }

        if (string.Equals(request.InvocationKind, "QuickLaunch", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.InvocationKind, "QuickLaunchFallback", StringComparison.OrdinalIgnoreCase))
        {
            var validated = ExplorerActivationValidator.Normalize(request);
            var capturedDir = string.Equals(validated.InvocationKind, "QuickLaunchFallback", StringComparison.OrdinalIgnoreCase)
                ? null
                : validated.WorkingDirectory;
            TriggerQuickLaunch(
                capturedDirectory: capturedDir,
                capturedSelection: null,
                sessionId: Interlocked.Increment(ref _quickLaunchSequence));
            return;
        }

        _launcherWindow.ShowForActivation(request);
        if (!string.IsNullOrWhiteSpace(_launcherWindow.WorkingDirectory) &&
            Directory.Exists(_launcherWindow.WorkingDirectory))
        {
            RecentDirectoryStore.Record(_launcherWindow.WorkingDirectory);
        }
    }

    private void TriggerQuickLaunch(
        string? capturedDirectory,
        CapturedSelectionText? capturedSelection,
        long sessionId)
    {
        if (_launcherWindow is null || _config is null)
        {
            return;
        }

        var recentDirs = RecentDirectoryStore.LoadExisting();
        _launcherWindow.ShowQuickLaunch(new QuickLaunchContext(
            CapturedDirectory: capturedDirectory,
            ConfiguredDefaultDirectory: _config.Settings.QuickLaunchDefaultDirectory,
            RecentDirectories: recentDirs,
            CapturedSelection: capturedSelection,
            SessionId: sessionId));
    }

    private async Task HandleGlobalHotkeyPressedAsync()
    {
        if (_launcherWindow is null || _config is null)
        {
            return;
        }

        if (_launcherWindow.IsVisible && _launcherWindow.IsActive)
        {
            _launcherWindow.Hide();
            return;
        }

        var foregroundSnapshot = SelectedTextCaptureService.CaptureForegroundSnapshot();
        var capturedExplorerDir = ForegroundExplorerPathResolver.TryGetActiveFolderPath(foregroundSnapshot.WindowHandle);
        var sessionId = Interlocked.Increment(ref _quickLaunchSequence);

        if (!_config.Settings.CaptureSelectionOnHotkey ||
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

            if (_config.Settings.AllowClipboardFallbackOnHotkey)
            {
                var rawFallback = await SelectedTextCaptureService.TryReadSelectionViaClipboardFallbackAsync(
                    foregroundSnapshot,
                    Dispatcher,
                    cts.Token);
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
                        _ = Dispatcher.InvokeAsync(() =>
                            _launcherWindow?.TryAttachCapturedSelection(sessionId, captured));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private HotkeyRegistrationResult SyncGlobalHotkey(AppSettings settings)
    {
        if (_globalHotkeyManager is null)
        {
            return new HotkeyRegistrationResult(
                IsEnabled: settings.GlobalHotkeyEnabled,
                Status: HotkeyRegistrationStatusKind.Disabled,
                Gesture: settings.GlobalHotkeyGesture,
                Win32ErrorCode: 0);
        }

        var result = _globalHotkeyManager.Apply(settings.GlobalHotkeyEnabled, settings.GlobalHotkeyGesture);
        var hint = result.Status == HotkeyRegistrationStatusKind.Registered && !string.IsNullOrWhiteSpace(result.Gesture)
            ? GlobalHotkeySpec.FormatDisplay(result.Gesture)
            : null;
        _trayIcon?.UpdateHotkeyHint(hint);
        return result;
    }

    private void HandleModelChanged(string targetId, string? modelId)
    {
        if (_configStore is null || _config is null)
        {
            return;
        }

        var normalizedModel = string.IsNullOrWhiteSpace(modelId) ? null : modelId.Trim();
        var updatedPresets = new Dictionary<string, PresetTargetConfig>(_config.Settings.Presets, StringComparer.OrdinalIgnoreCase);

        if (updatedPresets.TryGetValue(targetId, out var existing))
        {
            updatedPresets[targetId] = existing with { LastModelId = normalizedModel };
        }
        else
        {
            var resolved = _config.BuiltInPresets.FirstOrDefault(p =>
                string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase));
            if (resolved is null)
            {
                return;
            }

            updatedPresets[targetId] = new PresetTargetConfig
            {
                Enabled = resolved.Enabled,
                Order = resolved.Order,
                ExecutableOverride = resolved.ExecutableOverride,
                ExtraArgs = resolved.ExtraArgs,
                Models = resolved.Models ?? [],
                LastModelId = normalizedModel,
                LastLaunchModeId = resolved.LastLaunchModeId,
            };
        }

        var updatedSettings = _config.Settings with { Presets = updatedPresets };
        var updatedBuiltIns = _config.BuiltInPresets
            .Select(p => string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? p with { LastModelId = normalizedModel }
                : p)
            .ToArray();
        var updatedTargets = _config.Targets
            .Select(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? t with { LastModelId = normalizedModel }
                : t)
            .ToArray();

        _config = _config with
        {
            Settings = updatedSettings,
            BuiltInPresets = updatedBuiltIns,
            Targets = updatedTargets,
        };
        SaveSettingsSafe(updatedSettings);
    }

    private void HandleLaunchModeChanged(string targetId, string? launchModeId)
    {
        if (_configStore is null || _config is null)
        {
            return;
        }

        var normalizedMode = string.IsNullOrWhiteSpace(launchModeId) ? null : launchModeId.Trim();
        var updatedPresets = new Dictionary<string, PresetTargetConfig>(_config.Settings.Presets, StringComparer.OrdinalIgnoreCase);

        if (updatedPresets.TryGetValue(targetId, out var existing))
        {
            updatedPresets[targetId] = existing with { LastLaunchModeId = normalizedMode };
        }
        else
        {
            var resolved = _config.BuiltInPresets.FirstOrDefault(p =>
                string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase));
            if (resolved is null)
            {
                return;
            }

            updatedPresets[targetId] = new PresetTargetConfig
            {
                Enabled = resolved.Enabled,
                Order = resolved.Order,
                ExecutableOverride = resolved.ExecutableOverride,
                ExtraArgs = resolved.ExtraArgs,
                Models = resolved.Models ?? [],
                LastModelId = resolved.LastModelId,
                LastLaunchModeId = normalizedMode,
            };
        }

        var updatedSettings = _config.Settings with { Presets = updatedPresets };
        var updatedBuiltIns = _config.BuiltInPresets
            .Select(p => string.Equals(p.Preset.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? p with { LastLaunchModeId = normalizedMode }
                : p)
            .ToArray();
        var updatedTargets = _config.Targets
            .Select(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase)
                ? t with { LastLaunchModeId = normalizedMode }
                : t)
            .ToArray();

        _config = _config with
        {
            Settings = updatedSettings,
            BuiltInPresets = updatedBuiltIns,
            Targets = updatedTargets,
        };
        SaveSettingsSafe(updatedSettings);
    }

    private void OpenSettingsWindow() => OpenSettingsWindow(0, null);

    private void OpenSettingsWindow(
        int initialTabIndex,
        ExplorerIntegrationRepairResult? initialExplorerRepairResult)
    {
        if (_configStore is null || _config is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            if (initialTabIndex > 0)
            {
                _settingsWindow.SelectSection(initialTabIndex);
            }

            WindowPlacementHelper.ForceForeground(_settingsWindow);
            return;
        }

        // Lazy-instantiate SettingsWindow; freed immediately when closed
        var window = new SettingsWindow(
            initialConfig: _config,
            configDirectory: _configStore.ConfigDirectory,
            themeManager: _themeManager!,
            languageManager: _languageManager!,
            uiScaleManager: _uiScaleManager!,
            targetProber: _targetProber!,
            terminalHostProber: _terminalHostProber!,
            onSaveSettings: HandleSaveSettingsFromWindow,
            onSaveTemplates: HandleSaveTemplatesFromWindow,
            onReloadFromDisk: ReloadConfigurationFromDisk,
            onOpenConfigDirectory: OpenConfigDirectory,
            onOpenLogDirectory: AppLogStore.OpenLogDirectory,
            onBuildDiagnosticsReport: BuildDiagnosticsReport,
            onDiscoverModels: (target, exeOverride, ct) =>
                _modelDiscoveryService!.DiscoverAsync(target, exeOverride, ct),
            onRequestShutdownForRepair: ExitApplication,
            onGetHotkeyStatus: () => _globalHotkeyManager?.CurrentStatus ?? new HotkeyRegistrationResult(
                IsEnabled: _config.Settings.GlobalHotkeyEnabled,
                Status: HotkeyRegistrationStatusKind.Disabled,
                Gesture: _config.Settings.GlobalHotkeyGesture,
                Win32ErrorCode: 0),
            onSetHotkeyPaused: paused => _globalHotkeyManager?.SetPaused(paused),
            initialTabIndex: initialTabIndex,
            initialExplorerRepairResult: initialExplorerRepairResult);
        window.Closed += (_, _) => _settingsWindow = null;

        _settingsWindow = window;
        window.Show();
        WindowPlacementHelper.ForceForeground(window);
    }

    private static int? TryParseOpenSettingsTabIndex(string[] args)
    {
        foreach (var arg in args)
        {
            if (string.Equals(arg, "--open-settings", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (arg.StartsWith("--open-settings=", StringComparison.OrdinalIgnoreCase))
            {
                var section = arg["--open-settings=".Length..].Trim();
                return section.ToLowerInvariant() switch
                {
                    "agents" => 0,
                    "templates" => 1,
                    "activation" or "launcher" => 2,
                    "terminal" => 3,
                    "appearance" => 4,
                    "general" or "about" or "data" or "explorer" => 5,
                    _ => 0,
                };
            }
        }

        return null;
    }

    private static string? TryParseFlagValue(string[] args, string prefix)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var value = arg[prefix.Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        return null;
    }

    private void HandleSaveSettingsFromWindow(AppSettings settings)
    {
        if (_configStore is null)
        {
            return;
        }

        var presetsUnchanged = _config is not null && ArePresetConfigsEqual(_config.Settings.Presets, settings.Presets);
        var languageChanged = _config is not null &&
            !string.Equals(
                AppLanguageModes.ResolveEffectiveLanguage(_config.Settings.Language),
                AppLanguageModes.ResolveEffectiveLanguage(settings.Language),
                StringComparison.OrdinalIgnoreCase);

        _configStore.SaveSettings(settings);

        var updated = presetsUnchanged && !languageChanged && _config is not null
            ? _config with { Settings = settings }
            : _configStore.Load();
        ApplyConfigSnapshot(updated);
    }

    private static bool ArePresetConfigsEqual(
        Dictionary<string, PresetTargetConfig>? left,
        Dictionary<string, PresetTargetConfig>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        foreach (var (key, leftValue) in left)
        {
            if (!right.TryGetValue(key, out var rightValue))
            {
                return false;
            }

            if (leftValue.Enabled != rightValue.Enabled ||
                leftValue.Order != rightValue.Order ||
                !string.Equals(leftValue.ExecutableOverride, rightValue.ExecutableOverride, StringComparison.Ordinal) ||
                !string.Equals(leftValue.LastModelId, rightValue.LastModelId, StringComparison.Ordinal) ||
                !string.Equals(leftValue.LastLaunchModeId, rightValue.LastLaunchModeId, StringComparison.Ordinal))
            {
                return false;
            }

            var leftArgs = leftValue.ExtraArgs ?? [];
            var rightArgs = rightValue.ExtraArgs ?? [];
            if (!leftArgs.SequenceEqual(rightArgs, StringComparer.Ordinal))
            {
                return false;
            }

            var leftModels = leftValue.Models ?? [];
            var rightModels = rightValue.Models ?? [];
            if (!leftModels.SequenceEqual(rightModels))
            {
                return false;
            }
        }

        return true;
    }

    private void HandleSaveTemplatesFromWindow(IReadOnlyList<PromptTemplate> templates)
    {
        if (_configStore is null)
        {
            return;
        }

        _configStore.SaveTemplates(templates);
        if (_config is not null)
        {
            var updated = _config with { Templates = templates.ToArray() };
            ApplyConfigSnapshot(updated);
        }
        else
        {
            ApplyConfigSnapshot(_configStore.Load());
        }
    }

    private LauncherConfigSnapshot ReloadConfigurationFromDisk()
    {
        if (_configStore is null)
        {
            return _config ?? new LauncherConfigSnapshot(
                DefaultConfigFactory.CreateDefaultTargets(),
                [],
                [],
                DefaultConfigFactory.CreateDefaultTemplates(),
                DefaultConfigFactory.CreateDefaultSettings(),
                []);
        }

        var reloaded = _configStore.Load();
        ApplyConfigSnapshot(reloaded);
        return reloaded;
    }

    private void ApplyConfigSnapshot(LauncherConfigSnapshot snapshot)
    {
        _config = snapshot;
        _languageManager?.ApplyMode(snapshot.Settings.Language);
        _themeManager?.ApplyMode(snapshot.Settings.ThemeMode);
        _uiScaleManager?.Apply(snapshot.Settings.UiScale);
        AutoStartRegistration.Sync(snapshot.Settings.AutoStart);
        ContextMenuTitleRegistration.Sync(snapshot.Settings.ContextMenuTitle);
        _trayIcon?.SetVisible(snapshot.Settings.ShowTrayIcon);
        _ = SyncGlobalHotkey(snapshot.Settings);
        _launcherWindow?.ApplyConfig(snapshot);
    }

    private void OpenConfigDirectory()
    {
        if (_configStore is null)
        {
            return;
        }

        _configStore.EnsureInitialized();
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_configStore.ConfigDirectory}\"",
            UseShellExecute = true,
        });
    }

    private string BuildDiagnosticsReport()
    {
        var snapshot = _config ?? ReloadConfigurationFromDisk();
        return DiagnosticsReportService.BuildReport(
            snapshot,
            _configStore?.ConfigDirectory ?? LauncherConfigStore.GetDefaultConfigDirectory(),
            _targetProber!,
            _terminalHostProber!);
    }

    private void ExitApplication()
    {
        _settingsWindow?.Close();
        if (_launcherWindow is not null)
        {
            _launcherWindow.AllowClose = true;
        }

        Shutdown(0);
    }

    private void SaveSettingsSafe(AppSettings settings)
    {
        try
        {
            _configStore?.SaveSettings(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WriteLocalLog("settings-save-error.log", exception.ToString());
        }
    }

    private static string? TryParseDirectDirectoryArgument(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (string.Equals(arg, "--activation-file", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (string.Equals(arg, "--dir", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--cwd", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    return args[i + 1].Trim().Trim('"');
                }

                return null;
            }

            if (arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--dir=".Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            if (arg.StartsWith("--cwd=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--cwd=".Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            if (!arg.StartsWith('-'))
            {
                var candidate = arg.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string?[] GetAmbientLaunchDirectories()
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

    private static ExplorerActivationRequest CreateQuickLaunchRequest(string? capturedDirectory) => new(
        ProtocolVersion: ExplorerActivationProtocol.Version,
        RequestId: Guid.NewGuid(),
        WorkingDirectory: !string.IsNullOrWhiteSpace(capturedDirectory) && Directory.Exists(capturedDirectory)
            ? capturedDirectory
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        SelectedPaths: [],
        CursorPosition: null,
        ExplorerWindowHandle: 0,
        InvocationKind: !string.IsNullOrWhiteSpace(capturedDirectory) && Directory.Exists(capturedDirectory)
            ? "QuickLaunch"
            : "QuickLaunchFallback",
        Timestamp: DateTimeOffset.UtcNow);

    private static void WriteLocalLog(string fileName, string content)
    {
        AppLogStore.WriteLog(fileName, content);
    }
}

internal static class ProcessEnvironmentBootstrap
{
    [ModuleInitializer]
    internal static void Initialize() => EnsureWindowsDirectoryEnvironment();

    internal static void EnsureWindowsDirectoryEnvironment()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("windir")))
        {
            return;
        }

        var windowsDirectory = Environment.GetEnvironmentVariable("windir", EnvironmentVariableTarget.Machine);
        if (!string.IsNullOrWhiteSpace(windowsDirectory))
        {
            Environment.SetEnvironmentVariable("windir", windowsDirectory, EnvironmentVariableTarget.Process);
        }
    }
}
