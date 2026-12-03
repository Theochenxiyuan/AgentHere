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

    protected override void OnStartup(StartupEventArgs e)
    {
        ProcessEnvironmentBootstrap.EnsureWindowsDirectoryEnvironment();
        base.OnStartup(e);

        var startInBackground = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        var initialSettingsTabIndex = TryParseOpenSettingsTabIndex(e.Args);
        var repairResultPath = TryParseFlagValue(e.Args, "--explorer-repair-result=");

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

        _instanceMutex = new Mutex(true, InstanceMutexName, out var ownsMutex);
        if (!ownsMutex)
        {
            var activationToForward = initialActivation;
            if (activationToForward is null && !startInBackground)
            {
                activationToForward = CreateQuickLaunchRequest(Environment.CurrentDirectory);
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

            AutoStartRegistration.Sync(_config.Settings.AutoStart);
            ContextMenuTitleRegistration.Sync(_config.Settings.ContextMenuTitle);

            _launcherWindow = new PromptLauncherWindow(
                themeManager: _themeManager,
                languageManager: _languageManager,
                onLaunch: HandleLaunchAsync,
                onTargetChanged: HandleTargetChanged,
                onModelChanged: HandleModelChanged,
                onLaunchModeChanged: HandleLaunchModeChanged,
                onOpenSettings: OpenSettingsWindow,
                onExitApp: ExitApplication);
            _launcherWindow.ApplyConfig(_config);
            _launcherWindow.PrewarmHidden();

            _trayIcon = new TrayIconController(
                themeManager: _themeManager,
                onOpenSettings: OpenSettingsWindow,
                onExit: ExitApplication,
                onActivateQuickLaunch: () => _launcherWindow?.ShowQuickLaunch(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
            _trayIcon.SetVisible(_config.Settings.ShowTrayIcon);

            _activationServer = new ActivationPipeServer(
                request => _ = Dispatcher.InvokeAsync(() => _launcherWindow?.ShowForActivation(request)),
                exception => WriteLocalLog("activation-pipe-error.log", exception.ToString()));
            _activationServer.Start();

            if (initialActivation is not null)
            {
                _launcherWindow.ShowForActivation(initialActivation);
            }
            else if (!startInBackground)
            {
                _launcherWindow.ShowQuickLaunch(Environment.CurrentDirectory);
            }

            if (initialSettingsTabIndex.HasValue || !string.IsNullOrWhiteSpace(repairResultPath))
            {
                var repairResult = ExplorerIntegrationService.TryConsumeDetachedRepairResult(repairResultPath);
                OpenSettingsWindow(
                    initialSettingsTabIndex ?? (repairResult is not null ? 2 : 0),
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
                _config.Templates);
            if (!string.IsNullOrWhiteSpace(composedPrompt))
            {
                TryCopyTextToClipboard(composedPrompt);
            }
        }

        try
        {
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

    private void HandleTargetChanged(string targetId)
    {
        if (_configStore is null || _config is null)
        {
            return;
        }

        var updatedSettings = _config.Settings with { LastTargetId = targetId };
        _config = _config with { Settings = updatedSettings };
        SaveSettingsSafe(updatedSettings);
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
                    "general" => 2,
                    "appearance" => 3,
                    "terminal" => 4,
                    "about" => 5,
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
        AutoStartRegistration.Sync(snapshot.Settings.AutoStart);
        ContextMenuTitleRegistration.Sync(snapshot.Settings.ContextMenuTitle);
        _trayIcon?.SetVisible(snapshot.Settings.ShowTrayIcon);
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

    private static ExplorerActivationRequest CreateQuickLaunchRequest(string workingDirectory) => new(
        ProtocolVersion: ExplorerActivationProtocol.Version,
        RequestId: Guid.NewGuid(),
        WorkingDirectory: Directory.Exists(workingDirectory)
            ? workingDirectory
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        SelectedPaths: [],
        CursorPosition: null,
        ExplorerWindowHandle: 0,
        InvocationKind: "QuickLaunch",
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
