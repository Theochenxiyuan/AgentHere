using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Settings;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI;

public partial class SettingsWindow : Window, ISettingsPageHost
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;

    // COLORREF (0x00BBGGRR) matching BgSidebar in OpenCodeDark (#171616) and OpenCodeLight (#F6F4F3)
    private const int DarkCaptionColorRef = 0x00161617;
    private const int LightCaptionColorRef = 0x00F3F4F6;

    private readonly string _configDirectory;
    private readonly ThemeManager _themeManager;
    private readonly LanguageManager _languageManager;
    private readonly UiScaleManager _uiScaleManager;
    private readonly TargetProber _targetProber;
    private readonly TerminalHostProber _terminalHostProber;
    private readonly EnvironmentHealthService _environmentHealthService;
    private readonly Func<LauncherConfigSnapshot> _onGetCurrentSnapshot;
    private readonly Action<AppSettings> _onSaveSettings;
    private readonly Action<Func<AppSettings, AppSettings>> _onUpdateDirectorySettings;
    private readonly Action<IReadOnlyList<PromptTemplate>> _onSaveTemplates;
    private readonly Func<LauncherConfigSnapshot> _onReloadFromDisk;
    private readonly Action _onOpenConfigDirectory;
    private readonly Action _onOpenLogDirectory;
    private readonly Func<string> _onBuildDiagnosticsReport;
    private readonly Action _onOpenOnboardingGuide;
    private readonly Func<TargetProfile, string?, CancellationToken, Task<ModelDiscoveryResult>> _onDiscoverModels;
    private readonly Action _onRequestShutdownForRepair;
    private readonly Func<HotkeyRegistrationResult> _onGetHotkeyStatus;
    private readonly Action<bool> _onSetHotkeyPaused;
    private readonly PromptHistoryBindings _promptHistory;
    private readonly UpdateBindings _updates;

    private double _appliedUiScale = 1d;
    private System.Windows.Size _baseWindowSize;
    private System.Windows.Size _baseMinWindowSize;
    private int _activeTabIndex;
    private bool _restoreMaximizedOnSourceInit;
    private bool _isPrewarming;

    internal SettingsWindow(
        LauncherConfigSnapshot initialConfig,
        string configDirectory,
        ThemeManager themeManager,
        LanguageManager languageManager,
        UiScaleManager uiScaleManager,
        TargetProber targetProber,
        TerminalHostProber terminalHostProber,
        EnvironmentHealthService environmentHealthService,
        Func<LauncherConfigSnapshot> onGetCurrentSnapshot,
        Action<AppSettings> onSaveSettings,
        Action<Func<AppSettings, AppSettings>> onUpdateDirectorySettings,
        Action<IReadOnlyList<PromptTemplate>> onSaveTemplates,
        Func<LauncherConfigSnapshot> onReloadFromDisk,
        Action onOpenConfigDirectory,
        Action onOpenLogDirectory,
        Func<string> onBuildDiagnosticsReport,
        Action onOpenOnboardingGuide,
        Func<TargetProfile, string?, CancellationToken, Task<ModelDiscoveryResult>> onDiscoverModels,
        Action onRequestShutdownForRepair,
        Func<HotkeyRegistrationResult> onGetHotkeyStatus,
        Action<bool> onSetHotkeyPaused,
        PromptHistoryBindings promptHistory,
        UpdateBindings updates,
        int initialTabIndex = SettingsSections.Agents,
        ExplorerIntegrationRepairResult? initialExplorerRepairResult = null)
    {
        _configDirectory = configDirectory;
        _themeManager = themeManager;
        _languageManager = languageManager;
        _uiScaleManager = uiScaleManager;
        _targetProber = targetProber;
        _terminalHostProber = terminalHostProber;
        _environmentHealthService = environmentHealthService;
        _onGetCurrentSnapshot = onGetCurrentSnapshot;
        _onSaveSettings = onSaveSettings;
        _onUpdateDirectorySettings = onUpdateDirectorySettings;
        _onSaveTemplates = onSaveTemplates;
        _onReloadFromDisk = onReloadFromDisk;
        _onOpenConfigDirectory = onOpenConfigDirectory;
        _onOpenLogDirectory = onOpenLogDirectory;
        _onBuildDiagnosticsReport = onBuildDiagnosticsReport;
        _onOpenOnboardingGuide = onOpenOnboardingGuide;
        _onDiscoverModels = onDiscoverModels;
        _onRequestShutdownForRepair = onRequestShutdownForRepair;
        _onGetHotkeyStatus = onGetHotkeyStatus;
        _onSetHotkeyPaused = onSetHotkeyPaused;
        _promptHistory = promptHistory;
        _updates = updates;

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);
        var displayVersion = $"v{AppVersionHelper.GetDisplayVersion()}";
        SidebarVersionText.Text = displayVersion;

        _baseWindowSize = new System.Windows.Size(Width, Height);
        _baseMinWindowSize = new System.Windows.Size(MinWidth, MinHeight);
        _appliedUiScale = _uiScaleManager.Scale;
        SettingsRootGrid.LayoutTransform = UiScaleManager.CreateTransform(_appliedUiScale);
        ApplyScaledMinSize(SystemParameters.WorkArea);

        var savedWindowState = SettingsWindowStateStore.Load();
        WindowPlacementHelper.ApplySettingsWindowPlacement(
            this,
            savedWindowState,
            _baseWindowSize.Width * _appliedUiScale,
            _baseWindowSize.Height * _appliedUiScale);
        _restoreMaximizedOnSourceInit = savedWindowState?.IsMaximized == true;

        HistoryPanel.Initialize(this, _promptHistory);
        HistoryPanel.ApplyTheme(_themeManager.IsDark);
        AgentsPanel.Initialize(this);
        TemplatesPanel.Initialize(this);
        LauncherPanel.Initialize(this);
        ShortcutsPanel.Initialize(this);
        FoldersPanel.Initialize(this);
        InputPromptPanel.Initialize(this);
        TerminalPanel.Initialize(this);
        AppearancePanel.Initialize(this);
        AboutPanel.Initialize(this, _updates);
        GeneralPanel.Initialize(this);
        EnvironmentHealthModalOverlay.Initialize(
            healthService: _environmentHealthService,
            getSnapshot: _onGetCurrentSnapshot,
            onEnableBuiltInAgents: ids => AgentsPanel.EnablePresetsById(ids),
            onNavigateToAgent: presetId =>
            {
                SelectTab(SettingsSections.Agents);
                AgentsPanel.SelectPresetById(presetId);
            },
            onSelectTerminal: (hostMode, terminalId, persist) =>
            {
                if (!persist)
                {
                    SelectTab(SettingsSections.Terminal);
                }

                TerminalPanel.SelectTerminal(hostMode, terminalId, persist);
            },
            onNavigateToSection: SelectTab,
            onCopyDiagnostics: CopyDiagnosticsReportFromOverlay,
            onShowStatus: ShowSidebarStatus);
        ModelSyncModalOverlay.Closed += OnModelSyncPickerClosed;

        _themeManager.ThemeChanged += OnThemeChanged;
        _languageManager.LanguageChanged += OnLanguageChanged;
        _uiScaleManager.ScaleChanged += OnUiScaleChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        UpdateModalShadow(_themeManager.IsDark);
        LoadSnapshotIntoUi(initialConfig);
        SelectTab(SettingsSections.Clamp(initialTabIndex));
        if (initialExplorerRepairResult is not null)
        {
            GeneralPanel.ShowExplorerRepairResultToast(initialExplorerRepairResult);
        }
    }

    internal void SelectSection(int index) => SelectTab(SettingsSections.Clamp(index));

    internal void RevealUpdateSection()
    {
        SelectTab(SettingsSections.About);
        AboutPanel.RevealAboutCard();
    }

    /// <summary>Loads templates and layout for every section without showing the window, then closes it.</summary>
    internal void PrewarmAndClose()
    {
        _isPrewarming = true;
        UIElement[] panels = [HistoryPanel, AgentsPanel, TemplatesPanel, LauncherPanel, ShortcutsPanel, FoldersPanel, InputPromptPanel, TerminalPanel, AppearancePanel, GeneralPanel, AboutPanel];
        foreach (var panel in panels)
        {
            panel.Visibility = Visibility.Visible;
        }

        var size = new System.Windows.Size(_baseWindowSize.Width, _baseWindowSize.Height);
        SettingsRootGrid.Measure(size);
        SettingsRootGrid.Arrange(new Rect(size));
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyDwmTitleBarTheme(_themeManager.IsDark);
        if (_restoreMaximizedOnSourceInit)
        {
            _restoreMaximizedOnSourceInit = false;
            WindowState = WindowState.Maximized;
        }
    }

    private void OnThemeChanged(bool isDark)
    {
        HistoryPanel.ApplyTheme(isDark);
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            ApplyDwmTitleBarTheme(isDark);
            UpdateModalShadow(isDark);
        });
    }

    private void UpdateModalShadow(bool isDark)
    {
        ShareOverlay.UpdateShadow(isDark);
        ModelSyncModalOverlay.UpdateShadow(isDark);
        EnvironmentHealthModalOverlay.UpdateShadow(isDark);
        ConfirmModalOverlay.UpdateShadow(isDark);
        StatusToastHost.UpdateShadow(isDark);
    }

    private void OnLanguageChanged(string effectiveLanguage)
    {
        HistoryPanel.RefreshLocalizedText();
        AgentsPanel.RefreshLocalizedText(effectiveLanguage);
        ShareOverlay.RefreshLocalizedText();
        ModelSyncModalOverlay.RefreshLocalizedText();
        EnvironmentHealthModalOverlay.RefreshLocalizedText();
        TemplatesPanel.RefreshLocalizedText();
        LauncherPanel.RefreshLocalizedText();
        ShortcutsPanel.RefreshLocalizedText();
        FoldersPanel.RefreshLocalizedText();
        InputPromptPanel.RefreshLocalizedText();
        TerminalPanel.RefreshLocalizedText();
        AppearancePanel.RefreshLocalizedText();
        GeneralPanel.RefreshLocalizedText();
        AboutPanel.RefreshLocalizedText();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _onSetHotkeyPaused(false);
        if (_isPrewarming)
        {
            return;
        }

        SettingsWindowStateStore.SaveFromWindow(this);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _onSetHotkeyPaused(false);
        AgentsPanel.CancelModelSync();
        EnvironmentHealthModalOverlay.CancelScan();
        AboutPanel.OnWindowClosed();
        HistoryPanel.Detach();
        StatusToastHost.StopTimer();
        ModelSyncModalOverlay.Closed -= OnModelSyncPickerClosed;
        _themeManager.ThemeChanged -= OnThemeChanged;
        _languageManager.LanguageChanged -= OnLanguageChanged;
        _uiScaleManager.ScaleChanged -= OnUiScaleChanged;
    }

    private void ApplyDwmTitleBarTheme(bool isDark)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var darkMode = isDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

        var captionColor = isDark ? DarkCaptionColorRef : LightCaptionColorRef;
        _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref captionColor, sizeof(int));
    }

    private void LoadSnapshotIntoUi(LauncherConfigSnapshot snapshot)
    {
        // AgentsPanel must load first so LauncherPanel sees the current enabled presets when populating agent dropdowns.
        AgentsPanel.Load(snapshot);
        HistoryPanel.Load(snapshot);
        ShareOverlay.Close();
        TemplatesPanel.Load(snapshot);
        LauncherPanel.Load(snapshot);
        ShortcutsPanel.Load(snapshot);
        FoldersPanel.Load(snapshot);
        InputPromptPanel.Load(snapshot);
        TerminalPanel.Load(snapshot);
        AppearancePanel.Load(snapshot);
        GeneralPanel.Load(snapshot);
        AboutPanel.Load(snapshot);
    }

    private void SelectTab(int index)
    {
        ShareOverlay.Close();
        _activeTabIndex = index;

        HistoryPanel.Visibility = index == SettingsSections.History ? Visibility.Visible : Visibility.Collapsed;
        AgentsPanel.Visibility = index == SettingsSections.Agents ? Visibility.Visible : Visibility.Collapsed;
        TemplatesPanel.Visibility = index == SettingsSections.Templates ? Visibility.Visible : Visibility.Collapsed;
        LauncherPanel.Visibility = index == SettingsSections.Activation ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsPanel.Visibility = index == SettingsSections.Shortcuts ? Visibility.Visible : Visibility.Collapsed;
        FoldersPanel.Visibility = index == SettingsSections.Folders ? Visibility.Visible : Visibility.Collapsed;
        InputPromptPanel.Visibility = index == SettingsSections.InputPrompt ? Visibility.Visible : Visibility.Collapsed;
        TerminalPanel.Visibility = index == SettingsSections.Terminal ? Visibility.Visible : Visibility.Collapsed;
        AppearancePanel.Visibility = index == SettingsSections.Appearance ? Visibility.Visible : Visibility.Collapsed;
        GeneralPanel.Visibility = index == SettingsSections.General ? Visibility.Visible : Visibility.Collapsed;
        AboutPanel.Visibility = index == SettingsSections.About ? Visibility.Visible : Visibility.Collapsed;

        NavHistoryButton.Tag = index == SettingsSections.History ? "Active" : null;
        NavAgentsButton.Tag = index == SettingsSections.Agents ? "Active" : null;
        NavTemplatesButton.Tag = index == SettingsSections.Templates ? "Active" : null;
        NavLauncherButton.Tag = index == SettingsSections.Activation ? "Active" : null;
        NavShortcutsButton.Tag = index == SettingsSections.Shortcuts ? "Active" : null;
        NavFoldersButton.Tag = index == SettingsSections.Folders ? "Active" : null;
        NavInputPromptButton.Tag = index == SettingsSections.InputPrompt ? "Active" : null;
        NavTerminalButton.Tag = index == SettingsSections.Terminal ? "Active" : null;
        NavAppearanceButton.Tag = index == SettingsSections.Appearance ? "Active" : null;
        NavGeneralButton.Tag = index == SettingsSections.General ? "Active" : null;
        NavAboutButton.Tag = index == SettingsSections.About ? "Active" : null;

        if (index == SettingsSections.History)
        {
            HistoryPanel.RefreshForDisplay();
        }
        else if (index == SettingsSections.Shortcuts)
        {
            ShortcutsPanel.RefreshForDisplay();
        }
    }

    private AppSettings BuildCurrentSettings()
    {
        // The launcher updates these while this window stays open, so read the live values.
        var current = _onGetCurrentSnapshot().Settings;
        var settings = new AppSettings
        {
            LastTargetId = current.LastTargetId,
            LastQuickLaunchTargetId = AppSettings.NormalizeOptionalId(current.LastQuickLaunchTargetId),
            FavoriteDirectories = current.FavoriteDirectories,
            QuickLaunchDefaultDirectory = current.QuickLaunchDefaultDirectory,
        };

        settings = AgentsPanel.ApplyToSettings(settings);
        settings = HistoryPanel.ApplyToSettings(settings);
        settings = TemplatesPanel.ApplyToSettings(settings);
        settings = LauncherPanel.ApplyToSettings(settings);
        settings = ShortcutsPanel.ApplyToSettings(settings);
        settings = InputPromptPanel.ApplyToSettings(settings);
        settings = TerminalPanel.ApplyToSettings(settings);
        settings = AppearancePanel.ApplyToSettings(settings);
        settings = GeneralPanel.ApplyToSettings(settings);
        settings = AboutPanel.ApplyToSettings(settings);
        return settings;
    }

    private bool PersistSettings(string successMessage)
    {
        try
        {
            var settings = BuildCurrentSettings();
            _onSaveSettings(settings);
            ShowSidebarStatus(successMessage, isError: false);
            return true;
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_SaveFailed", exception.Message), isError: true);
            return false;
        }
    }

    private bool PersistTemplates(IReadOnlyList<PromptTemplate> templates, string? successMessage)
    {
        try
        {
            _onSaveTemplates(templates);
            if (!string.IsNullOrEmpty(successMessage))
            {
                ShowSidebarStatus(successMessage, isError: false);
            }

            return true;
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Templates_Status_SaveFailed", exception.Message), isError: true);
            return false;
        }
    }

    private void ShowSidebarProgress(string message) =>
        StatusToastHost.ShowProgress(message);

    private void ShowSidebarStatus(string message, bool isError) =>
        StatusToastHost.ShowStatus(message, isError);

    private void CloseModelSyncPicker()
    {
        AgentsPanel.CancelModelSync();
        ModelSyncModalOverlay.Close();
    }

    private void OnModelSyncPickerClosed() =>
        AgentsPanel.CancelModelSync();

    private void OnNavHistoryClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.History);
    private void OnNavAgentsClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Agents);
    private void OnNavTemplatesClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Templates);
    private void OnNavLauncherClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Activation);
    private void OnNavShortcutsClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Shortcuts);
    private void OnNavFoldersClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Folders);
    private void OnNavInputPromptClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.InputPrompt);
    private void OnNavTerminalClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Terminal);
    private void OnNavAppearanceClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.Appearance);
    private void OnNavGeneralClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.General);
    private void OnNavAboutClick(object sender, RoutedEventArgs e) => SelectTab(SettingsSections.About);

    private void OnUiScaleChanged(double scale)
    {
        var ratio = scale / _appliedUiScale;
        _appliedUiScale = scale;
        SettingsRootGrid.LayoutTransform = UiScaleManager.CreateTransform(scale);

        var workArea = WindowPlacementHelper.GetWorkAreaDips(this);
        ApplyScaledMinSize(workArea);
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        // Resize with the content so the layout keeps its proportions, staying on the current monitor.
        var width = Math.Clamp(Width * ratio, MinWidth, Math.Max(MinWidth, workArea.Width - 24));
        var height = Math.Clamp(Height * ratio, MinHeight, Math.Max(MinHeight, workArea.Height - 24));
        var centerX = Left + (Width / 2);
        var centerY = Top + (Height / 2);
        Width = width;
        Height = height;
        Left = Math.Clamp(centerX - (width / 2), workArea.Left, Math.Max(workArea.Left, workArea.Right - width));
        Top = Math.Clamp(centerY - (height / 2), workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height));
    }

    private void ApplyScaledMinSize(Rect workArea)
    {
        // Large scales on small screens would otherwise push the minimum size past the work area.
        MinWidth = Math.Min(_baseMinWindowSize.Width * _appliedUiScale, Math.Max(_baseMinWindowSize.Width, workArea.Width - 24));
        MinHeight = Math.Min(_baseMinWindowSize.Height * _appliedUiScale, Math.Max(_baseMinWindowSize.Height, workArea.Height - 24));
    }

    private string? BrowseForExecutable(string? currentPath)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = Loc.Get("Str_Settings_Terminal_BrowseFilter"),
            CheckFileExists = true,
            Multiselect = false,
        };

        if (!string.IsNullOrWhiteSpace(currentPath))
        {
            try
            {
                var trimmed = currentPath.Trim().Trim('"');
                var dir = System.IO.Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrWhiteSpace(dir) && System.IO.Directory.Exists(dir))
                {
                    dialog.InitialDirectory = dir;
                }
            }
            catch
            {
            }
        }

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? BrowseForFolder(string title, string initialDirectory)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = title,
            InitialDirectory = initialDirectory,
        };

        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private void ReloadFromDisk()
    {
        var reloaded = _onReloadFromDisk();
        LoadSnapshotIntoUi(reloaded);
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_Reloaded"), isError: false);
    }

    private void RestoreAllDefaultSettings()
    {
        try
        {
            CloseModelSyncPicker();
            EnvironmentHealthModalOverlay.Close();
            var defaultSettings = DefaultConfigFactory.CreateDefaultSettings();
            var defaultLanguage = AppLanguageModes.ResolveEffectiveLanguage(defaultSettings.Language);
            var defaultTemplates = DefaultConfigFactory.CreateDefaultTemplates(defaultLanguage);

            _onSaveSettings(defaultSettings);
            _onSaveTemplates(defaultTemplates);

            var reloaded = _onReloadFromDisk();
            LoadSnapshotIntoUi(reloaded);
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_ResetAll"), isError: false);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_SaveFailed", exception.Message), isError: true);
        }
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (ConfirmModalOverlay.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                ConfirmModalOverlay.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
            }

            return;
        }

        if (EnvironmentHealthModalOverlay.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                EnvironmentHealthModalOverlay.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
            }

            return;
        }

        if (ModelSyncModalOverlay.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                CloseModelSyncPicker();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
            }

            return;
        }

        if (ShareOverlay.IsOpen)
        {
            if (e.Key == Key.Escape && e.OriginalSource is not System.Windows.Controls.ComboBox { IsDropDownOpen: true })
            {
                ShareOverlay.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Escape && TemplatesPanel.DismissImportMenu())
        {
            e.Handled = true;
            return;
        }

        if (ShortcutsPanel.IsRecording)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (_activeTabIndex)
            {
                case SettingsSections.Agents:
                    AgentsPanel.TryHandleSaveShortcut();
                    break;
                case SettingsSections.Templates:
                    TemplatesPanel.TryHandleSaveShortcut();
                    break;
                case SettingsSections.Shortcuts:
                    ShortcutsPanel.TryHandleSaveShortcut();
                    break;
                case SettingsSections.InputPrompt:
                    InputPromptPanel.TryHandleSaveShortcut();
                    break;
                case SettingsSections.Terminal:
                    TerminalPanel.TryHandleSaveShortcut();
                    break;
                case SettingsSections.General:
                    GeneralPanel.TryHandleSaveShortcut();
                    break;
            }

            e.Handled = true;
        }
    }

    string ISettingsPageHost.ConfigDirectory => _configDirectory;
    ThemeManager ISettingsPageHost.ThemeManager => _themeManager;
    LanguageManager ISettingsPageHost.LanguageManager => _languageManager;
    TargetProber ISettingsPageHost.TargetProber => _targetProber;
    TerminalHostProber ISettingsPageHost.TerminalHostProber => _terminalHostProber;

    bool ISettingsPageHost.PersistSettings(string successMessage) => PersistSettings(successMessage);
    bool ISettingsPageHost.PersistTemplates(IReadOnlyList<PromptTemplate> templates, string? successMessage) =>
        PersistTemplates(templates, successMessage);

    AppSettings ISettingsPageHost.UpdateDirectorySettings(Func<AppSettings, AppSettings> update)
    {
        try
        {
            _onUpdateDirectorySettings(update);
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_Saved"), isError: false);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_SaveFailed", exception.Message), isError: true);
        }

        return _onGetCurrentSnapshot().Settings;
    }

    void ISettingsPageHost.ShowStatus(string message, bool isError) => ShowSidebarStatus(message, isError);
    void ISettingsPageHost.ShowProgress(string message) => ShowSidebarProgress(message);
    void ISettingsPageHost.ShowTemplateExport(IReadOnlyList<PromptTemplate> templates, string? selectedTrigger) =>
        ShareOverlay.OpenExport(this, templates, selectedTrigger);

    void ISettingsPageHost.ShowTemplateImport(ConfigShareBundle bundle, TemplateImportPlan plan, Func<TemplateImportResult, bool> apply) =>
        ShareOverlay.OpenImport(this, bundle, plan, apply);

    void ISettingsPageHost.ShowConfirmModal(
        string title,
        string message,
        string actionText,
        Action onConfirm,
        bool isDestructive,
        Action? onCancel) =>
        ConfirmModalOverlay.Show(title, message, actionText, onConfirm, isDestructive, onCancel);
    void ISettingsPageHost.ShowActionToast(string message, string actionText, Action onAction) =>
        StatusToastHost.ShowAction(message, actionText, onAction);

    void ISettingsPageHost.OpenTemplateDraft(string body)
    {
        SelectTab(SettingsSections.Templates);
        TemplatesPanel.OpenDraftWithBody(body, onSaved: () => SelectTab(SettingsSections.History));
    }

    Task<ModelDiscoveryResult> ISettingsPageHost.DiscoverModelsAsync(
        TargetProfile target,
        string? executableOverride,
        CancellationToken ct) =>
        _onDiscoverModels(target, executableOverride, ct);

    void ISettingsPageHost.OpenModelSyncPicker(
        EditablePresetItem target,
        ModelDiscoveryResult result,
        ModelSyncPlan plan,
        Action<IReadOnlyList<ModelOption>> onApply) =>
        ModelSyncModalOverlay.Open(target, result, plan, onApply);

    void ISettingsPageHost.CloseModelSyncPicker() => CloseModelSyncPicker();

    IReadOnlyList<(string Id, string DisplayName)> ISettingsPageHost.GetActiveTargetChoices() =>
        AgentsPanel.BuildActiveTargetChoices();

    void ISettingsPageHost.NotifyAvailableTargetsChanged() =>
        LauncherPanel.RefreshEntryDefaultAgentComboBoxes();

    string? ISettingsPageHost.BrowseForExecutable(string? currentPath) => BrowseForExecutable(currentPath);
    string? ISettingsPageHost.BrowseForFolder(string title, string initialDirectory) => BrowseForFolder(title, initialDirectory);
    void ISettingsPageHost.FocusWindow() => Focus();

    HotkeyRegistrationResult ISettingsPageHost.GetHotkeyStatus() => _onGetHotkeyStatus();
    void ISettingsPageHost.SetHotkeyPaused(bool paused) => _onSetHotkeyPaused(paused);

    private void CopyDiagnosticsReportFromOverlay()
    {
        try
        {
            var report = _onBuildDiagnosticsReport();
            System.Windows.Clipboard.SetText(report);
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_DiagnosticsCopied"), isError: false);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_DiagnosticsCopyFailed", exception.Message), isError: true);
        }
    }

    internal void OpenEnvironmentHealthOverlay() => EnvironmentHealthModalOverlay.Open();

    internal void ReloadFromSnapshot(LauncherConfigSnapshot snapshot) => LoadSnapshotIntoUi(snapshot);

    internal void RefreshFolderSettings(AppSettings settings) => FoldersPanel.Refresh(settings);

    void ISettingsPageHost.OpenConfigDirectory() => _onOpenConfigDirectory();
    void ISettingsPageHost.OpenLogDirectory() => _onOpenLogDirectory();
    string ISettingsPageHost.BuildDiagnosticsReport() => _onBuildDiagnosticsReport();
    void ISettingsPageHost.OpenEnvironmentHealth() => EnvironmentHealthModalOverlay.Open();
    void ISettingsPageHost.OpenOnboardingGuide() => _onOpenOnboardingGuide();
    void ISettingsPageHost.RequestShutdownForRepair() => _onRequestShutdownForRepair();
    void ISettingsPageHost.ReloadFromDisk() => ReloadFromDisk();
    void ISettingsPageHost.RestoreAllDefaultSettings() => RestoreAllDefaultSettings();

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
