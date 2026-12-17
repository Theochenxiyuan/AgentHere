using System.IO;
using System.Windows;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Activation;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.Shell.Updates;
using AgentHere.Desktop.UI;
using AgentHere.Desktop.UI.Launcher;
using AgentHere.Desktop.UI.Settings;

namespace AgentHere.Desktop;

public partial class App : System.Windows.Application
{
    private const string InstanceMutexName = "Local\\AgentHere.Desktop.v1";
    private static readonly TimeSpan AfterUpdateMutexWait = TimeSpan.FromSeconds(30);

    private Mutex? _instanceMutex;
    private ActivationPipeServer? _activationServer;
    private QuickLaunchCoordinator? _quickLaunchCoordinator;
    private TrayIconController? _trayIcon;
    private PromptLauncherWindow? _launcherWindow;
    private ClipboardToastWindow? _clipboardToastWindow;
    private ScreenPixelRect? _activeClipboardToastAnchor;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private AppConfigCoordinator? _configCoordinator;
    private TargetProber? _targetProber;
    private TerminalHostProber? _terminalHostProber;
    private EnvironmentHealthService? _environmentHealthService;
    private LaunchRouter? _launchRouter;
    private TargetModelDiscoveryService? _modelDiscoveryService;
    private ThemeManager? _themeManager;
    private LanguageManager? _languageManager;
    private UiScaleManager? _uiScaleManager;
    private PromptHistoryStore? _promptHistory;
    private PromptLaunchService? _promptLaunchService;
    private UpdateCoordinator? _updateCoordinator;
    private ClipboardImageMonitor? _clipboardImageMonitor;

    protected override void OnStartup(StartupEventArgs e)
    {
        ProcessEnvironmentBootstrap.EnsureWindowsDirectoryEnvironment();
        base.OnStartup(e);
        ClickGuard.Register();

        var launchArgs = LaunchArguments.Parse(e.Args);
        var startInBackground = launchArgs.StartInBackground;
        var initialSettingsTabIndex = launchArgs.OpenSettingsTabIndex;
        var repairResultPath = launchArgs.ExplorerRepairResultPath;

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

        var commandLineLaunch = initialActivation is null && !initialSettingsTabIndex.HasValue && !startInBackground && !launchArgs.Welcome
            ? QuickLaunchCoordinator.CreateCommandLineRequest(launchArgs.CommandLine, Environment.CurrentDirectory)
            : null;

        _instanceMutex = new Mutex(true, InstanceMutexName, out var ownsMutex);
        if (!ownsMutex && launchArgs.AfterUpdate)
        {
            ownsMutex = WaitForPreviousInstanceExit(_instanceMutex);
        }

        if (!ownsMutex)
        {
            var activationToForward = initialActivation ?? (initialSettingsTabIndex is int section
                ? ExplorerActivationRequest.ForSettings(section)
                : commandLineLaunch);
            try
            {
                if (activationToForward is not null &&
                    !ActivationPipeClient.TrySend(activationToForward, TimeSpan.FromSeconds(2)))
                {
                    WriteLocalLog("activation-forward-error.log", "Existing instance did not accept activation request within timeout.");
                }
            }
            catch (InvalidDataException exception)
            {
                WriteLocalLog("activation-forward-error.log", exception.ToString());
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
            var configStore = new LauncherConfigStore(shimResolver: shimResolver, protocolLocator: protocolLocator);
            var hadExistingSettings = File.Exists(configStore.SettingsPath);
            var savedOnboardingCompleted = OnboardingStateStore.LoadCompletedState();
            _configCoordinator = new AppConfigCoordinator(configStore, ApplyConfigSnapshot);
            _environmentHealthService = new EnvironmentHealthService(
                _targetProber,
                _terminalHostProber,
                shimResolver,
                GetCurrentHotkeyStatus);
            _launchRouter = new LaunchRouter(
                terminalLauncher: new TerminalLauncher(shimResolver, _terminalHostProber),
                herdrTerminalLauncher: new HerdrTerminalLauncher(_terminalHostProber, shimResolver),
                keroTerminalLauncher: new KeroTerminalLauncher(_terminalHostProber, shimResolver),
                ternTerminalLauncher: new TernTerminalLauncher(_terminalHostProber, shimResolver),
                openCodeDesktopLauncher: new OpenCodeDesktopLauncher(_targetProber),
                openChamberDesktopLauncher: new OpenChamberDesktopLauncher(_targetProber),
                desktopDeepLinkLauncher: new DesktopDeepLinkLauncher(_targetProber),
                shimResolver: shimResolver);
            _modelDiscoveryService = new TargetModelDiscoveryService(shimResolver);
            _promptHistory = new PromptHistoryStore();
            _promptLaunchService = new PromptLaunchService(
                _launchRouter,
                () => _configCoordinator?.Current,
                () => _languageManager?.EffectiveLanguage,
                _promptHistory);
            var config = _configCoordinator.LoadInitial();
            if (savedOnboardingCompleted is null && hadExistingSettings)
            {
                OnboardingStateStore.MarkCompleted();
                savedOnboardingCompleted = true;
            }
            else if (!hadExistingSettings)
            {
                OnboardingStateStore.DismissTargetShortcutHint();
            }

            _promptHistory.PruneExpired(config.Settings.PromptHistoryRetention);

            _languageManager.ApplyMode(config.Settings.Language);

            _themeManager = new ThemeManager();
            _themeManager.ApplyMode(config.Settings.ThemeMode);

            _uiScaleManager = new UiScaleManager();
            _uiScaleManager.Apply(config.Settings.UiScale);

            _clipboardToastWindow = new ClipboardToastWindow(_themeManager, _uiScaleManager);
            _launchRouter.ClipboardCopyCompleted += OnClipboardCopyCompleted;

            AutoStartRegistration.Sync(config.Settings.AutoStart);
            SendToRegistration.Sync(config.Settings.SendToShortcut);
            ContextMenuTitleRegistration.Sync(config.Settings.ContextMenuTitle);

            _clipboardImageMonitor = new ClipboardImageMonitor();
            _clipboardImageMonitor.SetEnabled(config.Settings.ClipboardImageHintEnabled);

            _launcherWindow = new PromptLauncherWindow(
                themeManager: _themeManager,
                languageManager: _languageManager,
                history: _promptHistory,
                onLaunch: HandleLauncherSubmitAsync,
                onTargetChanged: _configCoordinator.HandleTargetChanged,
                onModelChanged: _configCoordinator.HandleModelChanged,
                onLaunchModeChanged: _configCoordinator.HandleLaunchModeChanged,
                onWorkingDirectoryChanged: dir => RecentDirectoryStore.Record(dir),
                onOpenSettings: OpenSettingsAfterMenuHidden,
                onOpenHistory: OpenHistoryAfterMenuHidden,
                onExitApp: ExitApplication,
                onRunInline: HandleInlineRunAsync,
                clipboardImageMonitor: _clipboardImageMonitor,
                onDirectorySettingsChanged: _configCoordinator.HandleDirectorySettingsChanged);
            _launcherWindow.LauncherAppearing += () => _clipboardToastWindow?.HideImmediate();
            _launcherWindow.TargetShortcutHintPending = hadExistingSettings && OnboardingStateStore.ShouldShowTargetShortcutHint();
            _launcherWindow.ApplyConfig(config);
            _configCoordinator.RuntimeSettingsChanged += _launcherWindow.UpdateRuntimeSettings;
            _configCoordinator.RuntimeSettingsChanged += settings => _settingsWindow?.RefreshFolderSettings(settings);
            _launcherWindow.PrewarmHidden();

            _trayIcon = new TrayIconController(
                themeManager: _themeManager,
                uiScaleManager: _uiScaleManager,
                onOpenSettings: OpenSettingsAfterMenuHidden,
                onOpenHistory: OpenHistoryAfterMenuHidden,
                onExit: ExitApplication,
                onActivateQuickLaunch: () => _quickLaunchCoordinator?.TriggerQuickLaunch(capturedDirectory: null),
                onOpenUpdate: OpenUpdateSettingsAfterMenuHidden);
            _trayIcon.SetVisible(config.Settings.ShowTrayIcon);

            _updateCoordinator = new UpdateCoordinator(Dispatcher, onInstallerFinished: ExitApplication);
            _updateCoordinator.StatusChanged += status =>
                _trayIcon?.SetUpdateVersion(status.ShowsTrayEntry ? status.AvailableVersion : null);
            _updateCoordinator.Start(config.Settings.AutoCheckUpdates);

            _quickLaunchCoordinator = new QuickLaunchCoordinator(
                launcherWindow: _launcherWindow,
                dispatcher: Dispatcher,
                getConfig: () => _configCoordinator?.Current,
                updateTrayHotkeyHint: hint => _trayIcon?.UpdateHotkeyHint(hint),
                clipboardImageMonitor: _clipboardImageMonitor);
            _quickLaunchCoordinator.SyncGlobalHotkey(config.Settings);

            _activationServer = new ActivationPipeServer(
                request => _ = Dispatcher.InvokeAsync(() => ShowExplorerActivation(request)),
                exception => WriteLocalLog("activation-pipe-error.log", exception.ToString()));
            _activationServer.Start();

            var shouldShowOnboarding = Core.Diagnostics.EnvironmentHealthPlanner.ShouldShowOnboardingOnStartup(
                savedOnboardingCompleted: savedOnboardingCompleted,
                hasExistingSettingsBeforeInit: hadExistingSettings,
                startInBackground: startInBackground,
                welcomeRequested: launchArgs.Welcome,
                hasInitialActivation: initialActivation is not null,
                hasInitialSettingsTab: initialSettingsTabIndex.HasValue || !string.IsNullOrWhiteSpace(repairResultPath),
                isAfterUpdate: launchArgs.AfterUpdate);

            if (initialActivation is not null)
            {
                ShowExplorerActivation(initialActivation);
            }
            else if (shouldShowOnboarding)
            {
                OpenOnboardingWindow();
            }
            else if (commandLineLaunch is not null)
            {
                ShowExplorerActivation(commandLineLaunch);
            }

            if (initialSettingsTabIndex.HasValue || !string.IsNullOrWhiteSpace(repairResultPath))
            {
                var repairResult = ExplorerIntegrationService.TryConsumeDetachedRepairResult(repairResultPath);
                OpenSettingsWindow(
                    initialSettingsTabIndex ?? (repairResult is not null ? SettingsSections.General : SettingsSections.Agents),
                    repairResult);
            }

            SettingsWindowPrewarmer.Schedule(Dispatcher, TimeSpan.FromSeconds(3), CreatePrewarmSettingsWindow);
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
        _updateCoordinator?.Dispose();
        _quickLaunchCoordinator?.Dispose();
        _activationServer?.Dispose();
        _trayIcon?.Dispose();
        _onboardingWindow?.Close();
        _settingsWindow?.Close();
        if (_clipboardToastWindow is not null)
        {
            _clipboardToastWindow.AllowClose = true;
            _clipboardToastWindow.Close();
        }

        if (_launcherWindow is not null)
        {
            _launcherWindow.CancelInlineRun();
            _launcherWindow.AllowClose = true;
            _launcherWindow.Close();
        }

        if (_launchRouter is not null)
        {
            _launchRouter.ClipboardCopyCompleted -= OnClipboardCopyCompleted;
        }

        _clipboardImageMonitor?.Dispose();
        _instanceMutex?.Dispose();
        _launchRouter?.Dispose();
        _modelDiscoveryService?.Dispose();
        _themeManager?.Dispose();
        base.OnExit(e);
    }

    private async Task HandleLauncherSubmitAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace)
    {
        var anchor = _launcherWindow?.ConsumeLastSubmitCardBounds();
        _activeClipboardToastAnchor = anchor;
        try
        {
            var result = await HandleLaunchAsync(target, payload, isUnboundWorkspace);
            if (PromptHistoryDisplay.LaunchNotice(result) is { } notice)
            {
                _clipboardToastWindow?.ShowWarning(notice, anchor);
            }
        }
        finally
        {
            _activeClipboardToastAnchor = null;
        }
    }

    private async Task<PromptLaunchResult> HandleHistoryLaunchAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace)
    {
        _activeClipboardToastAnchor = _settingsWindow is { IsVisible: true } &&
            WindowPlacementHelper.TryGetWindowScreenBounds(_settingsWindow, out var bounds)
            ? bounds
            : null;
        try
        {
            return await HandleLaunchAsync(target, payload, isUnboundWorkspace);
        }
        finally
        {
            _activeClipboardToastAnchor = null;
        }
    }

    private void OnClipboardCopyCompleted(bool succeeded)
    {
        if (_clipboardToastWindow is null)
        {
            return;
        }

        var anchor = _activeClipboardToastAnchor;
        if (Dispatcher.CheckAccess())
        {
            _clipboardToastWindow.ShowCopyResult(succeeded, anchor);
        }
        else
        {
            _ = Dispatcher.InvokeAsync(() => _clipboardToastWindow.ShowCopyResult(succeeded, anchor));
        }
    }

    private Task<PromptLaunchResult> HandleLaunchAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace) =>
        _promptLaunchService?.LaunchAsync(target, payload, isUnboundWorkspace) ?? Task.FromResult(PromptLaunchResult.Succeeded);

    private Task<InlinePrintResult> HandleInlineRunAsync(
        TargetProfile target,
        InvocationPayload payload,
        bool isUnboundWorkspace,
        IProgress<InlinePrintSnapshot> progress,
        InlineRunControl control) =>
        _promptLaunchService?.RunInlineAsync(target, payload, isUnboundWorkspace, progress, control)
        ?? Task.FromException<InlinePrintResult>(new InvalidOperationException("Launch service is not ready."));

    private void ShowExplorerActivation(ExplorerActivationRequest request)
    {
        if (request.InvocationKind == ExplorerActivationRequest.OpenSettings && request.SettingsTabIndex is int section)
        {
            OpenSettingsWindow(SettingsSections.Clamp(section), null);
            return;
        }

        if (_launcherWindow is null)
        {
            return;
        }

        if (QuickLaunchInvocationKinds.IsQuickLaunch(request.InvocationKind))
        {
            _quickLaunchCoordinator?.TriggerQuickLaunch(ExplorerActivationValidator.Normalize(request));
            return;
        }

        _launcherWindow.ShowForActivation(request);
        if (!string.IsNullOrWhiteSpace(_launcherWindow.WorkingDirectory) &&
            Directory.Exists(_launcherWindow.WorkingDirectory))
        {
            RecentDirectoryStore.Record(_launcherWindow.WorkingDirectory);
        }
    }

    private void OpenSettingsWindow() => OpenSettingsWindow(initialTabIndex: null, initialExplorerRepairResult: null);

    private void OpenHistory() => OpenSettingsWindow(SettingsSections.History, null);

    private void OpenSettingsAfterMenuHidden() => UiDeferral.RunAfterHide(Dispatcher, OpenSettingsWindow);

    private void OpenHistoryAfterMenuHidden() => UiDeferral.RunAfterHide(Dispatcher, OpenHistory);

    private void OpenUpdateSettingsAfterMenuHidden() => UiDeferral.RunAfterHide(Dispatcher, () =>
    {
        OpenSettingsWindow(SettingsSections.About, null);
        _settingsWindow?.RevealUpdateSection();
    });

    /// <param name="initialTabIndex">Section to show; <c>null</c> keeps an open window on its current section.</param>
    private void OpenSettingsWindow(
        int? initialTabIndex,
        ExplorerIntegrationRepairResult? initialExplorerRepairResult)
    {
        var config = _configCoordinator?.Current;
        if (_configCoordinator is null || config is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            if (initialTabIndex is int sectionIndex)
            {
                _settingsWindow.SelectSection(sectionIndex);
            }

            WindowPlacementHelper.ForceForeground(_settingsWindow);
            return;
        }

        // Lazy-instantiate SettingsWindow; freed immediately when closed
        var window = CreateSettingsWindow(
            config,
            initialTabIndex ?? SettingsSections.Agents,
            initialExplorerRepairResult);
        window.Closed += (_, _) => _settingsWindow = null;

        _settingsWindow = window;
        window.Show();
        WindowPlacementHelper.ForceForeground(window);
    }

    private SettingsWindow? CreatePrewarmSettingsWindow()
    {
        var config = _configCoordinator?.Current;
        return _settingsWindow is null && config is not null
            ? CreateSettingsWindow(config, SettingsSections.Agents, initialExplorerRepairResult: null)
            : null;
    }

    private SettingsWindow CreateSettingsWindow(
        LauncherConfigSnapshot config,
        int initialTabIndex,
        ExplorerIntegrationRepairResult? initialExplorerRepairResult) =>
        new(
            initialConfig: config,
            configDirectory: _configCoordinator!.ConfigDirectory,
            themeManager: _themeManager!,
            languageManager: _languageManager!,
            uiScaleManager: _uiScaleManager!,
            targetProber: _targetProber!,
            terminalHostProber: _terminalHostProber!,
            environmentHealthService: _environmentHealthService!,
            onGetCurrentSnapshot: () => _configCoordinator?.Current ?? ReloadConfigurationFromDisk(),
            onSaveSettings: _configCoordinator.HandleSaveSettingsFromWindow,
            onUpdateDirectorySettings: _configCoordinator.HandleDirectorySettingsChanged,
            onSaveTemplates: _configCoordinator.HandleSaveTemplatesFromWindow,
            onReloadFromDisk: ReloadConfigurationFromDisk,
            onOpenConfigDirectory: _configCoordinator.OpenConfigDirectory,
            onOpenLogDirectory: AppLogStore.OpenLogDirectory,
            onBuildDiagnosticsReport: BuildDiagnosticsReport,
            onOpenOnboardingGuide: OpenOnboardingWindow,
            onDiscoverModels: (target, exeOverride, ct) =>
                _modelDiscoveryService!.DiscoverAsync(target, exeOverride, ct),
            onRequestShutdownForRepair: ExitApplication,
            onGetHotkeyStatus: GetCurrentHotkeyStatus,
            onSetHotkeyPaused: paused => _quickLaunchCoordinator?.SetHotkeyPaused(paused),
            promptHistory: new PromptHistoryBindings(
                Store: _promptHistory!,
                GetTargets: () => _configCoordinator?.Current?.Targets ?? config.Targets,
                Launch: HandleHistoryLaunchAsync,
                EditInLauncher: entry => _launcherWindow?.ShowWithHistoryEntry(entry),
                HasUnsentLauncherText: () => _launcherWindow?.HasUnsentPromptText == true),
            updates: new UpdateBindings(
                _updateCoordinator!,
                HasUnsentLauncherText: () => _launcherWindow?.HasUnsentPromptText == true),
            initialTabIndex: initialTabIndex,
            initialExplorerRepairResult: initialExplorerRepairResult);

    private LauncherConfigSnapshot ReloadConfigurationFromDisk()
    {
        if (_configCoordinator is null)
        {
            return new LauncherConfigSnapshot(
                DefaultConfigFactory.CreateDefaultTargets(),
                [],
                [],
                DefaultConfigFactory.CreateDefaultTemplates(),
                DefaultConfigFactory.CreateDefaultSettings(),
                []);
        }

        return _configCoordinator.ReloadFromDisk();
    }

    private void ApplyConfigSnapshot(LauncherConfigSnapshot snapshot)
    {
        _languageManager?.ApplyMode(snapshot.Settings.Language);
        _themeManager?.ApplyMode(snapshot.Settings.ThemeMode);
        _uiScaleManager?.Apply(snapshot.Settings.UiScale);
        AutoStartRegistration.Sync(snapshot.Settings.AutoStart);
        SendToRegistration.Sync(snapshot.Settings.SendToShortcut);
        ContextMenuTitleRegistration.Sync(snapshot.Settings.ContextMenuTitle);
        _trayIcon?.SetVisible(snapshot.Settings.ShowTrayIcon);
        _updateCoordinator?.ApplyAutoCheckSetting(snapshot.Settings.AutoCheckUpdates);
        _promptHistory?.PruneExpired(snapshot.Settings.PromptHistoryRetention);
        _ = _quickLaunchCoordinator?.SyncGlobalHotkey(snapshot.Settings);
        _clipboardImageMonitor?.SetEnabled(snapshot.Settings.ClipboardImageHintEnabled);
        _launcherWindow?.ApplyConfig(snapshot);
    }

    private string BuildDiagnosticsReport()
    {
        var snapshot = _configCoordinator?.Current ?? ReloadConfigurationFromDisk();
        return DiagnosticsReportService.BuildReport(
            snapshot,
            _configCoordinator?.ConfigDirectory ?? LauncherConfigStore.GetDefaultConfigDirectory(),
            _targetProber!,
            _terminalHostProber!);
    }

    private HotkeyRegistrationResult GetCurrentHotkeyStatus()
    {
        var currentSettings = _configCoordinator?.Current?.Settings ?? DefaultConfigFactory.CreateDefaultSettings();
        return _quickLaunchCoordinator?.CurrentHotkeyStatus ?? new HotkeyRegistrationResult(
            IsEnabled: currentSettings.GlobalHotkeyEnabled,
            Status: HotkeyRegistrationStatusKind.Disabled,
            Gesture: currentSettings.GlobalHotkeyGesture,
            Win32ErrorCode: 0);
    }

    private void OpenOnboardingWindow()
    {
        if (_configCoordinator is null || _environmentHealthService is null || _themeManager is null || _languageManager is null || _uiScaleManager is null)
        {
            return;
        }

        if (_onboardingWindow is not null)
        {
            if (_onboardingWindow.WindowState == WindowState.Minimized)
            {
                _onboardingWindow.WindowState = WindowState.Normal;
            }

            WindowPlacementHelper.ForceForeground(_onboardingWindow);
            return;
        }

        var window = new OnboardingWindow(
            themeManager: _themeManager,
            languageManager: _languageManager,
            uiScaleManager: _uiScaleManager,
            healthService: _environmentHealthService,
            getSnapshot: () => _configCoordinator.Current ?? ReloadConfigurationFromDisk(),
            onSaveSettings: settings =>
            {
                _configCoordinator.HandleSaveSettingsFromWindow(settings);
                if (_configCoordinator.Current is { } updated && _settingsWindow is not null)
                {
                    _settingsWindow.ReloadFromSnapshot(updated);
                }
            },
            getHotkeyStatus: GetCurrentHotkeyStatus,
            onSetHotkeyPaused: paused => _quickLaunchCoordinator?.SetHotkeyPaused(paused),
            onTryLauncher: preferredTargetId =>
            {
                if (!string.IsNullOrWhiteSpace(preferredTargetId))
                {
                    _configCoordinator.HandleTargetChanged(LauncherEntryKind.QuickLaunch, preferredTargetId);
                }

                _quickLaunchCoordinator?.TriggerQuickLaunch(capturedDirectory: null);
            },
            onOpenSettingsSection: section => OpenSettingsWindow(section, null));

        window.Closed += (_, _) => _onboardingWindow = null;
        _onboardingWindow = window;
        window.Show();
        WindowPlacementHelper.ForceForeground(window);
    }

    private void ExitApplication()
    {
        _onboardingWindow?.Close();
        _settingsWindow?.Close();
        if (_launcherWindow is not null)
        {
            _launcherWindow.AllowClose = true;
        }

        Shutdown(0);
    }

    /// <summary>
    /// The installer relaunches the app with <c>--after-update</c>; the old instance may still be shutting down.
    /// </summary>
    private static bool WaitForPreviousInstanceExit(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(AfterUpdateMutexWait);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    private static void WriteLocalLog(string fileName, string content)
    {
        AppLogStore.WriteLog(fileName, content);
    }
}
