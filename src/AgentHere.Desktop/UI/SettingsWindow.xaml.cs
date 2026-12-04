using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class SettingsWindow : Window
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
    private readonly Action<AppSettings> _onSaveSettings;
    private readonly Action<IReadOnlyList<PromptTemplate>> _onSaveTemplates;
    private readonly Func<LauncherConfigSnapshot> _onReloadFromDisk;
    private readonly Action _onOpenConfigDirectory;
    private readonly Action _onOpenLogDirectory;
    private readonly Func<string> _onBuildDiagnosticsReport;
    private readonly Func<TargetProfile, string?, CancellationToken, Task<ModelDiscoveryResult>> _onDiscoverModels;
    private readonly Action _onRequestShutdownForRepair;
    private readonly Func<HotkeyRegistrationResult> _onGetHotkeyStatus;
    private readonly Action<bool> _onSetHotkeyPaused;

    private readonly ObservableCollection<EditablePresetItem> _presets = [];
    private readonly ObservableCollection<EditablePresetItem> _visiblePresets = [];
    private readonly ObservableCollection<EditableTemplate> _templates = [];
    private readonly ObservableCollection<ConfiguredModelRow> _configuredModels = [];
    private readonly ObservableCollection<SyncModelGroup> _filteredDiscoveredGroups = [];
    private readonly List<SyncModelChoice> _allDiscoveredModels = [];
    private readonly DispatcherTimer _sidebarStatusClearTimer;

    private string? _lastTargetId;
    private string? _lastQuickLaunchTargetId;
    private string? _selectedExplorerDefaultTargetId;
    private string? _selectedQuickLaunchDefaultTargetId;
    private IReadOnlyList<TargetProfile> _customTargets = [];
    private string _committedGlobalHotkeyGesture = AppSettings.DefaultGlobalHotkeyGesture;
    private string _draftGlobalHotkeyGesture = AppSettings.DefaultGlobalHotkeyGesture;
    private bool _isRecordingGlobalHotkey;
    private string? _committedQuickLaunchDefaultDir;
    private string? _committedContextMenuTitle;
    private string _selectedThemeMode = AppThemeModes.System;
    private string _selectedLanguageMode = AppLanguageModes.System;
    private string _selectedContextMenuPlacementMode = LauncherPlacementModes.AnchorCenter;
    private string _selectedQuickLaunchPlacementMode = LauncherPlacementModes.AnchorCenter;
    private string _selectedLauncherWidth = LauncherWidthModes.Standard;
    private int _selectedUiScale = UiScaleLevels.Default;
    private double _appliedUiScale = 1d;
    private System.Windows.Size _baseWindowSize;
    private System.Windows.Size _baseMinWindowSize;
    private int _selectedLauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Default;
    private string _selectedTerminalHostMode = TerminalHostModes.Classic;
    private string _selectedClassicTerminalType = ClassicTerminalTypes.WindowsTerminal;
    private string _selectedAgentTerminalEnvironment = AgentTerminalEnvironments.Herdr;
    private Dictionary<string, string> _committedTerminalPathOverrides = new(StringComparer.OrdinalIgnoreCase);
    private string _selectedHerdrOpenBehavior = HerdrOpenBehaviors.ReuseSpaceTab;
    private string _selectedTerminalWindowBehavior = TerminalWindowBehaviors.NewTab;
    private string _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold;
    private PresetFilterMode _presetFilter = PresetFilterMode.All;
    private int _customTargetCount;
    private int _activeTabIndex;
    private bool _suppressFormEvents;
    private bool _isSyncingModels;
    private bool _isCheckingUpdates;
    private bool _isRepairingExplorerIntegration;
    private string? _latestReleaseUrl;
    private string? _latestReleaseVersion;
    private ExplorerIntegrationStatus? _explorerIntegrationStatus;
    private bool _restoreMaximizedOnSourceInit;
    private string? _activeModelSectionPresetId;
    private string? _activeDiscoveryFixedGroupName;
    private CancellationTokenSource? _modelSyncCts;
    private CancellationTokenSource? _updateCheckCts;
    private Action? _pendingConfirmAction;

    internal SettingsWindow(
        LauncherConfigSnapshot initialConfig,
        string configDirectory,
        ThemeManager themeManager,
        LanguageManager languageManager,
        UiScaleManager uiScaleManager,
        TargetProber targetProber,
        TerminalHostProber terminalHostProber,
        Action<AppSettings> onSaveSettings,
        Action<IReadOnlyList<PromptTemplate>> onSaveTemplates,
        Func<LauncherConfigSnapshot> onReloadFromDisk,
        Action onOpenConfigDirectory,
        Action onOpenLogDirectory,
        Func<string> onBuildDiagnosticsReport,
        Func<TargetProfile, string?, CancellationToken, Task<ModelDiscoveryResult>> onDiscoverModels,
        Action onRequestShutdownForRepair,
        Func<HotkeyRegistrationResult> onGetHotkeyStatus,
        Action<bool> onSetHotkeyPaused,
        int initialTabIndex = 0,
        ExplorerIntegrationRepairResult? initialExplorerRepairResult = null)
    {
        _configDirectory = configDirectory;
        _themeManager = themeManager;
        _languageManager = languageManager;
        _uiScaleManager = uiScaleManager;
        _targetProber = targetProber;
        _terminalHostProber = terminalHostProber;
        _onSaveSettings = onSaveSettings;
        _onSaveTemplates = onSaveTemplates;
        _onReloadFromDisk = onReloadFromDisk;
        _onOpenConfigDirectory = onOpenConfigDirectory;
        _onOpenLogDirectory = onOpenLogDirectory;
        _onBuildDiagnosticsReport = onBuildDiagnosticsReport;
        _onDiscoverModels = onDiscoverModels;
        _onRequestShutdownForRepair = onRequestShutdownForRepair;
        _onGetHotkeyStatus = onGetHotkeyStatus;
        _onSetHotkeyPaused = onSetHotkeyPaused;

        _sidebarStatusClearTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.6),
        };
        _sidebarStatusClearTimer.Tick += (_, _) =>
        {
            _sidebarStatusClearTimer.Stop();
            StatusToastHost.Visibility = Visibility.Collapsed;
        };

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);
        var displayVersion = $"v{AppVersionHelper.GetDisplayVersion()}";
        SidebarVersionText.Text = displayVersion;
        AboutVersionTitleText.Text = $"AgentHere {displayVersion}";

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

        PresetsListBox.ItemsSource = _visiblePresets;
        TemplatesListBox.ItemsSource = _templates;
        PresetModelsItems.ItemsSource = _configuredModels;
        DiscoveredModelGroupsItems.ItemsSource = _filteredDiscoveredGroups;
        OpenConfigDirButton.ToolTip = _configDirectory;

        _themeManager.ThemeChanged += OnThemeChanged;
        _languageManager.LanguageChanged += OnLanguageChanged;
        _uiScaleManager.ScaleChanged += OnUiScaleChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        UpdateModalShadow(_themeManager.IsDark);
        LoadSnapshotIntoUi(initialConfig);
        SelectTab(Math.Clamp(initialTabIndex, 0, 5));
        if (initialExplorerRepairResult is not null)
        {
            ShowExplorerRepairResultToast(initialExplorerRepairResult);
        }
    }

    internal void SelectSection(int index) => SelectTab(Math.Clamp(index, 0, 5));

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
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            ApplyDwmTitleBarTheme(isDark);
            UpdateModalShadow(isDark);
        });
    }

    private void UpdateModalShadow(bool isDark)
    {
        var opacity = isDark ? 0.55 : 0.22;
        ModelSyncModalShadow.Opacity = opacity;
        ConfirmModalShadow.Opacity = opacity;
        StatusToastShadow.Opacity = isDark ? 0.42 : 0.16;
    }

    private void OnLanguageChanged(string effectiveLanguage)
    {
        var localizedById = DefaultConfigFactory.CreateBuiltInPresets(effectiveLanguage)
            .ToDictionary(p => p.Id, p => p, StringComparer.OrdinalIgnoreCase);

        foreach (var preset in _presets)
        {
            if (localizedById.TryGetValue(preset.Id, out var localizedPreset))
            {
                preset.ApplyLocalizedMetadata(localizedPreset);
            }
            else
            {
                preset.RefreshLocalizedStrings();
            }
        }

        foreach (var tpl in _templates)
        {
            tpl.RefreshLocalizedStrings();
        }

        foreach (var group in _filteredDiscoveredGroups)
        {
            group.NotifySelectionChanged();
        }

        if (_customTargetCount > 0)
        {
            CustomTargetsNoticeText.Text = Loc.Format("Str_Settings_Agents_CustomTargetsNotice", _customTargetCount);
        }

        var selectedForSync = PresetsListBox.SelectedItem as EditablePresetItem;
        var selectedDiscoveryMode = selectedForSync is not null
            ? TargetModelDiscoveryService.GetDiscoveryMode(selectedForSync.Preset)
            : ModelDiscoveryMode.LocalSync;
        SyncModelsButton.Content = _isSyncingModels
            ? Loc.Get("Str_Settings_Agents_Models_Syncing")
            : GetSyncButtonLabel(selectedDiscoveryMode);

        if (ModelSyncModalOverlay.Visibility == Visibility.Visible)
        {
            if (selectedForSync is not null)
            {
                ModelSyncTargetBadgeText.Text = selectedForSync.DisplayName;
                ModelSyncModalTitleText.Text = selectedDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
                    ? Loc.Get("Str_Settings_Agents_Models_ModalTitlePresets")
                    : Loc.Get("Str_Settings_Agents_Models_ModalTitle");
            }

            UpdateApplySyncedModelsButtonLabel();
        }

        UpdatePresetDetail();
        UpdateTemplateEditor();
        RenderExplorerIntegrationStatus();
        RefreshUpdateControls();
        UpdateTerminalProbeBanners();
        RefreshEntryDefaultAgentComboBoxes();
        RefreshLocalizedComboBoxes();
        RefreshGlobalHotkeyStatusBadge();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _onSetHotkeyPaused(false);
        SettingsWindowStateStore.SaveFromWindow(this);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _onSetHotkeyPaused(false);
        CancelModelSync();
        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = null;
        _sidebarStatusClearTimer.Stop();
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
        _suppressFormEvents = true;
        try
        {
            _lastTargetId = snapshot.Settings.LastTargetId;
            _lastQuickLaunchTargetId = snapshot.Settings.LastQuickLaunchTargetId;
            _selectedExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(snapshot.Settings.ExplorerDefaultTargetId);
            _selectedQuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(snapshot.Settings.QuickLaunchDefaultTargetId);
            _customTargets = snapshot.CustomTargets;
            _customTargetCount = snapshot.CustomTargets.Count;
            _committedGlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(snapshot.Settings.GlobalHotkeyGesture);
            _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
            _committedQuickLaunchDefaultDir = AppSettings.NormalizeOptionalDirectory(snapshot.Settings.QuickLaunchDefaultDirectory);
            _committedContextMenuTitle = AppSettings.NormalizeContextMenuTitle(snapshot.Settings.ContextMenuTitle);
            _selectedThemeMode = AppThemeModes.Normalize(snapshot.Settings.ThemeMode);
            _selectedLanguageMode = AppLanguageModes.Normalize(snapshot.Settings.Language);
            _selectedContextMenuPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu);
            _selectedQuickLaunchPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch);
            _selectedLauncherWidth = LauncherWidthModes.Normalize(snapshot.Settings.LauncherWidth);
            _selectedUiScale = UiScaleLevels.Normalize(snapshot.Settings.UiScale);
            _selectedLauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Normalize(snapshot.Settings.LauncherBackgroundOpacity);
            _selectedTerminalHostMode = TerminalHostModes.Normalize(snapshot.Settings.TerminalHostMode);
            _selectedClassicTerminalType = ClassicTerminalTypes.Normalize(snapshot.Settings.ClassicTerminalType);
            _selectedAgentTerminalEnvironment = AgentTerminalEnvironments.Normalize(snapshot.Settings.AgentTerminalEnvironment);
            _committedTerminalPathOverrides = snapshot.Settings.TerminalPathOverrides is not null
                ? new Dictionary<string, string>(snapshot.Settings.TerminalPathOverrides, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _selectedHerdrOpenBehavior = HerdrOpenBehaviors.Normalize(snapshot.Settings.HerdrOpenBehavior);
            _selectedTerminalWindowBehavior = TerminalWindowBehaviors.Normalize(snapshot.Settings.TerminalWindowBehavior);
            _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(snapshot.Settings.NonInteractiveExitBehavior);

            ThemeSystemRadio.IsChecked = _selectedThemeMode == AppThemeModes.System;
            ThemeDarkRadio.IsChecked = _selectedThemeMode == AppThemeModes.Dark;
            ThemeLightRadio.IsChecked = _selectedThemeMode == AppThemeModes.Light;

            SelectComboBoxByTag(LanguageComboBox, _selectedLanguageMode);
            SelectComboBoxByTag(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            SelectComboBoxByTag(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);
            SelectComboBoxByTag(LauncherOpacityComboBox, GetLauncherOpacityComboTag());

            LauncherWidthCompactRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Compact;
            LauncherWidthStandardRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Standard;
            LauncherWidthWideRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Wide;
            LauncherWidthExtraWideRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.ExtraWide;

            UiScale90Radio.IsChecked = _selectedUiScale == 90;
            UiScale100Radio.IsChecked = _selectedUiScale == 100;
            UiScale110Radio.IsChecked = _selectedUiScale == 110;
            UiScale125Radio.IsChecked = _selectedUiScale == 125;
            UiScale150Radio.IsChecked = _selectedUiScale == 150;

            HostModeClassicRadio.IsChecked = _selectedTerminalHostMode == TerminalHostModes.Classic;
            HostModeAgentEnvRadio.IsChecked = _selectedTerminalHostMode == TerminalHostModes.AgentEnvironment;

            SelectComboBoxByTag(ClassicTerminalTypeComboBox, _selectedClassicTerminalType);
            ClassicTerminalExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedClassicTerminalType);

            SelectComboBoxByTag(AgentTerminalEnvComboBox, _selectedAgentTerminalEnvironment);
            AgentEnvExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
            SelectComboBoxByTag(HerdrOpenBehaviorComboBox, _selectedHerdrOpenBehavior);

            SelectComboBoxByTag(WtWindowBehaviorComboBox, _selectedTerminalWindowBehavior);
            SelectComboBoxByTag(NonInteractiveExitComboBox, _selectedNonInteractiveExitBehavior);

            GlobalHotkeyEnabledToggle.IsChecked = snapshot.Settings.GlobalHotkeyEnabled;
            GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
            CaptureSelectionOnHotkeyToggle.IsChecked = snapshot.Settings.CaptureSelectionOnHotkey;
            AllowClipboardFallbackToggle.IsChecked = snapshot.Settings.AllowClipboardFallbackOnHotkey;
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;

            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
            HideOnDeactivateToggle.IsChecked = snapshot.Settings.HideOnDeactivate;
            ShowTrayToggle.IsChecked = snapshot.Settings.ShowTrayIcon;
            AutoStartToggle.IsChecked = snapshot.Settings.AutoStart;

            _presets.Clear();
            foreach (var preset in snapshot.BuiltInPresets)
            {
                _presets.Add(EditablePresetItem.FromResolved(preset));
            }

            RefreshEntryDefaultAgentComboBoxes();
            UpdateFilterTabCounts();
            RebuildVisiblePresets(preferredSelection: null);

            _templates.Clear();
            foreach (var tpl in snapshot.Templates)
            {
                _templates.Add(EditableTemplate.FromModel(tpl));
            }

            if (_customTargetCount > 0)
            {
                CustomTargetsNoticeText.Text = Loc.Format("Str_Settings_Agents_CustomTargetsNotice", _customTargetCount);
                CustomTargetsNoticeBanner.Visibility = Visibility.Visible;
            }
            else
            {
                CustomTargetsNoticeBanner.Visibility = Visibility.Collapsed;
            }

            TemplatesListBox.SelectedIndex = _templates.Count > 0 ? 0 : -1;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdatePresetDetail();
        UpdateTemplateEditor();
        UpdateGlobalHotkeyControls();
        UpdateQuickLaunchDefaultDirControls();
        UpdateContextMenuTitleControls();
        RefreshExplorerIntegrationStatus();
        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
    }

    private void SelectTab(int index)
    {
        _activeTabIndex = index;

        AgentsPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        TemplatesPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        LauncherPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        TerminalPanel.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        AppearancePanel.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
        GeneralPanel.Visibility = index == 5 ? Visibility.Visible : Visibility.Collapsed;

        NavAgentsButton.Tag = index == 0 ? "Active" : null;
        NavTemplatesButton.Tag = index == 1 ? "Active" : null;
        NavLauncherButton.Tag = index == 2 ? "Active" : null;
        NavTerminalButton.Tag = index == 3 ? "Active" : null;
        NavAppearanceButton.Tag = index == 4 ? "Active" : null;
        NavGeneralButton.Tag = index == 5 ? "Active" : null;
    }

    private AppSettings BuildCurrentSettings()
    {
        var presetMap = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < _presets.Count; i++)
        {
            var item = _presets[i];
            var exeOverride = string.IsNullOrWhiteSpace(item.CommittedExecutableOverride)
                ? null
                : item.CommittedExecutableOverride.Trim();
            var extraArgs = item.CommittedExtraArgsText
                .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            presetMap[item.Id] = new PresetTargetConfig
            {
                Enabled = item.Enabled,
                Order = i,
                ExecutableOverride = exeOverride,
                ExtraArgs = extraArgs,
                Models = item.CommittedModels.ToArray(),
                LastModelId = item.LastModelId,
                LastLaunchModeId = item.LastLaunchModeId,
            };
        }

        var firstEnabledId = _presets.FirstOrDefault(p => p.Enabled)?.Id;
        var resolvedLastTargetId = !string.IsNullOrWhiteSpace(_lastTargetId) &&
            (_presets.Any(p => p.Enabled && string.Equals(p.Id, _lastTargetId, StringComparison.OrdinalIgnoreCase)) || _customTargetCount > 0)
            ? _lastTargetId
            : firstEnabledId;

        return new AppSettings
        {
            LastTargetId = resolvedLastTargetId,
            LastQuickLaunchTargetId = AppSettings.NormalizeOptionalId(_lastQuickLaunchTargetId),
            ExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedExplorerDefaultTargetId),
            QuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedQuickLaunchDefaultTargetId),
            GlobalHotkeyEnabled = GlobalHotkeyEnabledToggle.IsChecked == true,
            GlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(_committedGlobalHotkeyGesture),
            QuickLaunchDefaultDirectory = AppSettings.NormalizeOptionalDirectory(_committedQuickLaunchDefaultDir),
            CaptureSelectionOnHotkey = CaptureSelectionOnHotkeyToggle.IsChecked == true,
            AllowClipboardFallbackOnHotkey = AllowClipboardFallbackToggle.IsChecked == true,
            ShowTrayIcon = ShowTrayToggle.IsChecked == true,
            AutoStart = AutoStartToggle.IsChecked == true,
            HideOnDeactivate = HideOnDeactivateToggle.IsChecked == true,
            ContextMenuTitle = _committedContextMenuTitle,
            ThemeMode = _selectedThemeMode,
            Language = _selectedLanguageMode,
            ContextMenuPlacementMode = _selectedContextMenuPlacementMode,
            QuickLaunchPlacementMode = _selectedQuickLaunchPlacementMode,
            LauncherWidth = _selectedLauncherWidth,
            UiScale = _selectedUiScale,
            LauncherBackgroundOpacity = _selectedLauncherBackgroundOpacity,
            TerminalHostMode = _selectedTerminalHostMode,
            ClassicTerminalType = _selectedClassicTerminalType,
            AgentTerminalEnvironment = _selectedAgentTerminalEnvironment,
            TerminalPathOverrides = new Dictionary<string, string>(_committedTerminalPathOverrides, StringComparer.OrdinalIgnoreCase),
            HerdrOpenBehavior = _selectedHerdrOpenBehavior,
            TerminalWindowBehavior = _selectedTerminalWindowBehavior,
            NonInteractiveExitBehavior = _selectedNonInteractiveExitBehavior,
            Presets = presetMap,
        };
    }

    private bool PersistSettings(string successMessage)
    {
        try
        {
            var settings = BuildCurrentSettings();
            _lastTargetId = settings.LastTargetId;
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

    private bool PersistCommittedTemplates(string successMessage)
    {
        try
        {
            var committed = _templates
                .Where(t => !t.IsNewDraft)
                .Select(t => t.ToCommittedModel())
                .ToArray();

            _onSaveTemplates(committed);
            ShowSidebarStatus(successMessage, isError: false);
            return true;
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Templates_Status_SaveFailed", exception.Message), isError: true);
            return false;
        }
    }

    private void ShowSidebarProgress(string message)
    {
        _sidebarStatusClearTimer.Stop();
        StatusToastText.Text = message;
        StatusToastHost.Visibility = Visibility.Visible;
        StatusToastHost.IsHitTestVisible = false;
        StatusToastDismissButton.Visibility = Visibility.Collapsed;
        StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "BgPopup");
        StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "BgPopup");
        StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "BorderOuter");
        StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
    }

    private void ShowSidebarStatus(string message, bool isError)
    {
        _sidebarStatusClearTimer.Stop();
        StatusToastText.Text = message;
        StatusToastHost.Visibility = Visibility.Visible;

        if (isError)
        {
            StatusToastHost.IsHitTestVisible = true;
            StatusToastDismissButton.Visibility = Visibility.Visible;
            StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
            StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
            _sidebarStatusClearTimer.Interval = TimeSpan.FromSeconds(5.5);
            _sidebarStatusClearTimer.Start();
        }
        else
        {
            StatusToastHost.IsHitTestVisible = false;
            StatusToastDismissButton.Visibility = Visibility.Collapsed;
            StatusToastShadowLayer.SetResourceReference(Border.BackgroundProperty, "BgPopup");
            StatusToastBanner.SetResourceReference(Border.BackgroundProperty, "BgPopup");
            StatusToastBanner.SetResourceReference(Border.BorderBrushProperty, "BorderOuter");
            StatusToastText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            _sidebarStatusClearTimer.Interval = TimeSpan.FromSeconds(2.6);
            _sidebarStatusClearTimer.Start();
        }
    }

    private void OnDismissStatusToastClick(object sender, RoutedEventArgs e)
    {
        _sidebarStatusClearTimer.Stop();
        StatusToastHost.Visibility = Visibility.Collapsed;
    }

    private void SetTemplateValidationError(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            TemplateValidationErrorText.Text = string.Empty;
            TemplateValidationErrorText.Visibility = Visibility.Collapsed;
        }
        else
        {
            TemplateValidationErrorText.Text = message;
            TemplateValidationErrorText.Visibility = Visibility.Visible;
        }
    }

    private void UpdateFilterTabCounts()
    {
        var total = _presets.Count;
        var desktopCount = _presets.Count(p => p.IsDesktopApp);
        var cliCount = total - desktopCount;

        FilterAllCountText.Text = total.ToString();
        FilterCliCountText.Text = cliCount.ToString();
        FilterDesktopCountText.Text = desktopCount.ToString();
    }

    private void RebuildVisiblePresets(EditablePresetItem? preferredSelection)
    {
        _visiblePresets.Clear();
        foreach (var item in _presets)
        {
            var matches = _presetFilter switch
            {
                PresetFilterMode.Cli => !item.IsDesktopApp,
                PresetFilterMode.Desktop => item.IsDesktopApp,
                _ => true,
            };
            if (matches)
            {
                _visiblePresets.Add(item);
            }
        }

        if (preferredSelection is not null && _visiblePresets.Contains(preferredSelection))
        {
            PresetsListBox.SelectedItem = preferredSelection;
        }
        else
        {
            PresetsListBox.SelectedIndex = _visiblePresets.Count > 0 ? 0 : -1;
        }
    }

    private void UpdatePresetDetail()
    {
        var selected = PresetsListBox.SelectedItem as EditablePresetItem;
        PresetDetailPanel.IsEnabled = selected is not null;

        var isAllView = _presetFilter == PresetFilterMode.All;
        MovePresetUpButton.IsEnabled = isAllView && PresetsListBox.SelectedIndex > 0;
        MovePresetDownButton.IsEnabled = isAllView && PresetsListBox.SelectedIndex >= 0 && PresetsListBox.SelectedIndex < _visiblePresets.Count - 1;
        var sortTooltip = isAllView
            ? Loc.Get("Str_Settings_Agents_SortToolTip_All")
            : Loc.Get("Str_Settings_Agents_SortToolTip_Filtered");
        MovePresetUpButton.ToolTip = sortTooltip;
        MovePresetDownButton.ToolTip = sortTooltip;

        _suppressFormEvents = true;
        try
        {
            if (selected is null)
            {
                SelectedPresetTitleText.Text = string.Empty;
                SelectedPresetDescText.Text = string.Empty;
                SelectedPresetKindBadge.Visibility = Visibility.Collapsed;
                SelectedPresetPrefillBadge.Visibility = Visibility.Collapsed;
                PresetExeOverrideBox.Text = string.Empty;
                PresetExtraArgsBox.Text = string.Empty;
                PresetExtraArgsSection.Visibility = Visibility.Visible;
                PresetModelsSection.Visibility = Visibility.Collapsed;
                CloseModelSyncPicker();
                SelectedPresetProbeBanner.Visibility = Visibility.Collapsed;
                DiscardPresetButton.IsEnabled = false;
                SavePresetButton.IsEnabled = false;
                return;
            }

            if (!string.Equals(_activeModelSectionPresetId, selected.Id, StringComparison.OrdinalIgnoreCase))
            {
                _activeModelSectionPresetId = selected.Id;
                CloseModelSyncPicker();
                ManualModelIdBox.Text = string.Empty;
                ManualModelIdPlaceholder.Visibility = Visibility.Visible;
            }

            SelectedPresetTitleText.Text = selected.DisplayName;
            SelectedPresetDescText.Text = selected.Description;

            SelectedPresetKindBadge.Visibility = Visibility.Visible;
            SelectedPresetKindText.Text = selected.DetailKindBadgeText;
            SelectedPresetPrefillBadge.Visibility = selected.PrefillOnlyBadgeVisibility;
            if (selected.IsDesktopApp)
            {
                SelectedPresetKindBadge.SetResourceReference(Border.BackgroundProperty, "DesktopBadgeBg");
                SelectedPresetKindBadge.SetResourceReference(Border.BorderBrushProperty, "DesktopBadgeBorder");
                SelectedPresetKindText.SetResourceReference(TextBlock.ForegroundProperty, "DesktopBadgeFg");
                OverrideExecutableLabel.Text = Loc.Get("Str_Settings_Agents_ExeLabel_Desktop");
                PresetExtraArgsSection.Visibility = Visibility.Collapsed;
            }
            else
            {
                SelectedPresetKindBadge.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
                SelectedPresetKindBadge.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
                SelectedPresetKindText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
                OverrideExecutableLabel.Text = Loc.Get("Str_Settings_Agents_ExeLabel_Cli");
                PresetExtraArgsSection.Visibility = Visibility.Visible;
            }

            PresetModelsSection.Visibility = selected.SupportsModelSelection
                ? Visibility.Visible
                : Visibility.Collapsed;
            var discoveryMode = selected.SupportsModelSelection
                ? TargetModelDiscoveryService.GetDiscoveryMode(selected.Preset)
                : ModelDiscoveryMode.None;
            SyncModelsButton.Visibility = discoveryMode != ModelDiscoveryMode.None
                ? Visibility.Visible
                : Visibility.Collapsed;
            SyncModelsButton.Content = _isSyncingModels
                ? Loc.Get("Str_Settings_Agents_Models_Syncing")
                : GetSyncButtonLabel(discoveryMode);
            SyncModelsButton.ToolTip = discoveryMode == ModelDiscoveryMode.BuiltInPresets
                ? Loc.Format("Str_Settings_Agents_Models_PickPresetsToolTip", selected.DisplayName)
                : Loc.Format("Str_Settings_Agents_Models_SyncToolTipTarget", selected.DisplayName);
            PresetModelsEmptyText.Text = discoveryMode switch
            {
                ModelDiscoveryMode.BuiltInPresets => Loc.Get("Str_Settings_Agents_Models_EmptyPresets"),
                ModelDiscoveryMode.LocalSync => Loc.Get("Str_Settings_Agents_Models_Empty"),
                _ => Loc.Get("Str_Settings_Agents_Models_EmptyManual"),
            };
            ManualModelIdPlaceholder.Text = selected.Preset.RequiresProviderModelPrefix
                ? Loc.Get("Str_Settings_Agents_Models_ManualPlaceholder")
                : selected.Id.ToLowerInvariant() switch
                {
                    "pi" or "omp" => Loc.Get("Str_Settings_Agents_Models_ManualPlaceholder"),
                    "antigravity" => Loc.Get("Str_Settings_Agents_Models_ManualPlaceholderFlat"),
                    "codex" => Loc.Get("Str_Settings_Agents_Models_ManualPlaceholderCodex"),
                    "claude" => Loc.Get("Str_Settings_Agents_Models_ManualPlaceholderClaude"),
                    _ => Loc.Get("Str_Settings_Agents_Models_ManualPlaceholderFlexible"),
                };
            UpdatePresetModelsDescription(selected);
            RebuildConfiguredModelsList(selected);

            PresetExeOverrideBox.Text = selected.DraftExecutableOverride;
            PresetExtraArgsBox.Text = selected.DraftExtraArgsText;
            RenderProbeBanner(selected);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdatePresetActionButtons(selected);
    }

    private void UpdatePresetActionButtons(EditablePresetItem? selected)
    {
        var canSubmit = selected is not null && selected.IsDirty;
        DiscardPresetButton.IsEnabled = canSubmit;
        SavePresetButton.IsEnabled = canSubmit;
    }

    private void RenderProbeBanner(EditablePresetItem item)
    {
        SelectedPresetProbeBanner.Visibility = Visibility.Visible;
        if (item.IsDetected)
        {
            SelectedPresetProbeBanner.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            SelectedPresetProbeBanner.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            SelectedPresetProbeText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
            SelectedPresetProbeText.Text = !string.IsNullOrWhiteSpace(item.LocatedPath)
                ? Loc.Format("Str_Settings_Agents_Probe_DetectedPath", item.LocatedPath)
                : !string.IsNullOrWhiteSpace(item.ProtocolScheme)
                    ? Loc.Format("Str_Settings_Agents_Probe_DetectedProtocol", item.ProtocolScheme)
                    : Loc.Get("Str_Settings_Agents_Probe_Detected");
        }
        else
        {
            SelectedPresetProbeBanner.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            SelectedPresetProbeBanner.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            SelectedPresetProbeText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
            if (item.IsDesktopApp)
            {
                SelectedPresetProbeText.Text = !string.IsNullOrWhiteSpace(item.DraftExecutableOverride)
                    ? Loc.Get("Str_Settings_Agents_Probe_DesktopOverrideNotFound")
                    : Loc.Get("Str_Settings_Agents_Probe_DesktopNotFound");
            }
            else
            {
                SelectedPresetProbeText.Text = Loc.Format("Str_Settings_Agents_Probe_CliNotFound", item.DraftEffectiveExecutable);
            }
        }
    }

    private void ProbePresetItem(EditablePresetItem item, bool useDraftExecutable)
    {
        var exeOverride = useDraftExecutable ? item.DraftExecutableOverride : item.CommittedExecutableOverride;
        var probe = _targetProber.Probe(item.Preset, exeOverride);
        item.UpdateDetection(probe.Found, probe.LocatedPath);
    }

    private void UpdateTemplateEditor()
    {
        var selected = TemplatesListBox.SelectedItem as EditableTemplate;
        TemplateEditorForm.IsEnabled = selected is not null;
        TemplateEditorForm.Opacity = selected is not null ? 1.0 : 0.45;
        DeleteTemplateButton.IsEnabled = selected is not null;

        var isCommittedSelected = selected is not null && !selected.IsNewDraft;
        MoveTemplateUpButton.IsEnabled = isCommittedSelected && TemplatesListBox.SelectedIndex > 0;
        MoveTemplateDownButton.IsEnabled = isCommittedSelected &&
            TemplatesListBox.SelectedIndex >= 0 &&
            TemplatesListBox.SelectedIndex < _templates.Count - 1 &&
            !_templates[TemplatesListBox.SelectedIndex + 1].IsNewDraft;

        _suppressFormEvents = true;
        try
        {
            if (selected is null)
            {
                TemplateTriggerBox.Text = string.Empty;
                TemplateTitleBox.Text = string.Empty;
                TemplateDescriptionBox.Text = string.Empty;
                TemplateBodyBox.Text = string.Empty;
                DiscardTemplateButton.IsEnabled = false;
                SaveTemplateButton.IsEnabled = false;
                SetTemplateValidationError(null);
                return;
            }

            TemplateTriggerBox.Text = selected.DraftTrigger;
            TemplateTitleBox.Text = selected.DraftTitle;
            TemplateDescriptionBox.Text = selected.DraftDescription;
            TemplateBodyBox.Text = selected.DraftBody;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTemplateActionButtons(selected);
    }

    private void UpdateTemplateActionButtons(EditableTemplate? selected)
    {
        SetTemplateValidationError(null);
        if (selected is null)
        {
            DiscardTemplateButton.IsEnabled = false;
            SaveTemplateButton.IsEnabled = false;
            return;
        }

        var canSubmit = selected.IsNewDraft || selected.IsDirty;
        DiscardTemplateButton.Content = selected.IsNewDraft
            ? Loc.Get("Str_Settings_Templates_Btn_DiscardDraft")
            : Loc.Get("Str_Settings_Btn_Revert");
        DiscardTemplateButton.IsEnabled = canSubmit;
        SaveTemplateButton.IsEnabled = canSubmit;
    }

    private void OnNavAgentsClick(object sender, RoutedEventArgs e) => SelectTab(0);
    private void OnNavTemplatesClick(object sender, RoutedEventArgs e) => SelectTab(1);
    private void OnNavLauncherClick(object sender, RoutedEventArgs e) => SelectTab(2);
    private void OnNavTerminalClick(object sender, RoutedEventArgs e) => SelectTab(3);
    private void OnNavAppearanceClick(object sender, RoutedEventArgs e) => SelectTab(4);
    private void OnNavGeneralClick(object sender, RoutedEventArgs e) => SelectTab(5);

    private void OnThemeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        _selectedThemeMode = AppThemeModes.Normalize(mode);
        _themeManager.ApplyMode(_selectedThemeMode);
        _ = PersistSettings(Loc.Get("Str_Settings_Status_ThemeChanged"));
    }

    private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(LanguageComboBox) is not string mode)
        {
            return;
        }

        var normalized = AppLanguageModes.Normalize(mode);
        if (string.Equals(normalized, _selectedLanguageMode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedLanguageMode = normalized;
        _languageManager.ApplyMode(_selectedLanguageMode);
        _ = PersistSettings(Loc.Get("Str_Settings_Status_LanguageChanged"));
    }

    private void OnLauncherPlacementSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents ||
            sender is not System.Windows.Controls.ComboBox comboBox ||
            GetSelectedComboBoxTag(comboBox) is not string mode)
        {
            return;
        }

        var isQuickLaunch = ReferenceEquals(comboBox, QuickLaunchPlacementComboBox);
        var normalized = LauncherPlacementModes.Normalize(mode);
        var current = isQuickLaunch ? _selectedQuickLaunchPlacementMode : _selectedContextMenuPlacementMode;
        if (string.Equals(normalized, current, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (isQuickLaunch)
        {
            _selectedQuickLaunchPlacementMode = normalized;
        }
        else
        {
            _selectedContextMenuPlacementMode = normalized;
        }

        var label = normalized switch
        {
            LauncherPlacementModes.CursorAbove => Loc.Get("Str_Settings_Appearance_Placement_CursorAbove"),
            LauncherPlacementModes.CursorBelow => Loc.Get("Str_Settings_Appearance_Placement_CursorBelow"),
            LauncherPlacementModes.PrimaryCenter => Loc.Get("Str_Settings_Appearance_Placement_PrimaryCenter"),
            _ => Loc.Get("Str_Settings_Appearance_Placement_AnchorCenter"),
        };
        var entryTitle = Loc.Get(isQuickLaunch
            ? "Str_Settings_Launcher_Placement_QuickLaunch_Title"
            : "Str_Settings_Launcher_Placement_ContextMenu_Title");
        _ = PersistSettings(Loc.Format("Str_Settings_Status_PlacementChanged", entryTitle, label));
    }

    private void OnLauncherWidthRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        var normalized = LauncherWidthModes.Normalize(mode);
        if (string.Equals(normalized, _selectedLauncherWidth, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedLauncherWidth = normalized;
        var label = _selectedLauncherWidth switch
        {
            LauncherWidthModes.Compact => Loc.Get("Str_Settings_Launcher_Width_Compact"),
            LauncherWidthModes.Wide => Loc.Get("Str_Settings_Launcher_Width_Wide"),
            LauncherWidthModes.ExtraWide => Loc.Get("Str_Settings_Launcher_Width_ExtraWide"),
            _ => Loc.Get("Str_Settings_Launcher_Width_Standard"),
        };
        _ = PersistSettings(Loc.Format("Str_Settings_Status_LauncherWidthChanged", label));
    }

    private void OnUiScaleRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents ||
            sender is not System.Windows.Controls.RadioButton { Tag: string tag } ||
            !int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            return;
        }

        var normalized = UiScaleLevels.Normalize(percent);
        if (normalized == _selectedUiScale)
        {
            return;
        }

        _selectedUiScale = normalized;
        _ = PersistSettings(Loc.Format("Str_Settings_Status_UiScaleChanged", normalized));
    }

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

    private void OnLauncherOpacitySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents ||
            GetSelectedComboBoxTag(LauncherOpacityComboBox) is not string tag ||
            !int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            return;
        }

        var normalized = LauncherBackgroundOpacityLevels.Normalize(percent);
        if (normalized == _selectedLauncherBackgroundOpacity)
        {
            return;
        }

        _selectedLauncherBackgroundOpacity = normalized;
        var label = normalized >= LauncherBackgroundOpacityLevels.Maximum
            ? Loc.Get("Str_Settings_Appearance_Opacity_Opaque")
            : $"{normalized}%";
        _ = PersistSettings(Loc.Format("Str_Settings_Status_BackgroundOpacityChanged", label));
    }

    private void OnTerminalHostModeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        _selectedTerminalHostMode = TerminalHostModes.Normalize(mode);
        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
        var label = _selectedTerminalHostMode == TerminalHostModes.AgentEnvironment
            ? Loc.Get("Str_Settings_Terminal_HostMode_AgentEnv")
            : Loc.Get("Str_Settings_Terminal_HostMode_Classic");
        _ = PersistSettings(Loc.Format("Str_Settings_Status_TerminalHostModeChanged", label));
    }

    private void OnClassicTerminalTypeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(ClassicTerminalTypeComboBox) is not string type)
        {
            return;
        }

        var normalized = ClassicTerminalTypes.Normalize(type);
        if (string.Equals(normalized, _selectedClassicTerminalType, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedClassicTerminalType = normalized;
        _suppressFormEvents = true;
        try
        {
            ClassicTerminalExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedClassicTerminalType);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
        var label = GetStandardTerminalDisplayName(_selectedClassicTerminalType);
        _ = PersistSettings(Loc.Format("Str_Settings_Status_ClassicTerminalChanged", label));
    }

    private void OnClassicTerminalPathDraftChanged(object sender, TextChangedEventArgs e)
    {
        UpdateTerminalPlaceholdersAndButtons();
    }

    private void OnBrowseClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        var selected = BrowseForExecutable(ClassicTerminalExeOverrideBox.Text);
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        ClassicTerminalExeOverrideBox.Text = selected;
        UpdateClassicTerminalProbeBanner(useDraft: true);
    }

    private void OnProbeClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        var probe = UpdateClassicTerminalProbeBanner(useDraft: true);
        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_TerminalProbeFound"), isError: false);
        }
        else
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_TerminalProbeNotFound"), isError: true);
        }
    }

    private void OnDiscardClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            ClassicTerminalExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedClassicTerminalType);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalPlaceholdersAndButtons();
        UpdateClassicTerminalProbeBanner(useDraft: false);
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_TerminalPathDiscarded"), isError: false);
    }

    private void OnSaveClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        var trimmed = ClassicTerminalExeOverrideBox.Text.Trim();
        SetCommittedTerminalOverride(_selectedClassicTerminalType, trimmed);

        _suppressFormEvents = true;
        try
        {
            ClassicTerminalExeOverrideBox.Text = trimmed;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalPlaceholdersAndButtons();
        UpdateClassicTerminalProbeBanner(useDraft: false);
        _ = PersistSettings(Loc.Get("Str_Settings_Status_TerminalPathSaved"));
    }

    private void OnAgentTerminalEnvSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(AgentTerminalEnvComboBox) is not string env)
        {
            return;
        }

        var normalized = AgentTerminalEnvironments.Normalize(env);
        if (string.Equals(normalized, _selectedAgentTerminalEnvironment, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedAgentTerminalEnvironment = normalized;
        _suppressFormEvents = true;
        try
        {
            AgentEnvExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
        _ = PersistSettings(Loc.Format("Str_Settings_Status_AgentEnvChanged", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)));
    }

    private void OnAgentEnvPathDraftChanged(object sender, TextChangedEventArgs e)
    {
        UpdateTerminalPlaceholdersAndButtons();
    }

    private void OnBrowseAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        var selected = BrowseForExecutable(AgentEnvExeOverrideBox.Text);
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        AgentEnvExeOverrideBox.Text = selected;
        UpdateAgentEnvProbeBanner(useDraft: true);
    }

    private void OnProbeAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        var probe = UpdateAgentEnvProbeBanner(useDraft: true);
        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_TerminalProbeFound"), isError: false);
        }
        else
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_TerminalProbeNotFound"), isError: true);
        }
    }

    private void OnDiscardAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            AgentEnvExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalPlaceholdersAndButtons();
        UpdateAgentEnvProbeBanner(useDraft: false);
        ShowSidebarStatus(
            Loc.Format("Str_Settings_Status_AgentEnvPathDiscarded", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)),
            isError: false);
    }

    private void OnSaveAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        var trimmed = AgentEnvExeOverrideBox.Text.Trim();
        SetCommittedTerminalOverride(_selectedAgentTerminalEnvironment, trimmed);

        _suppressFormEvents = true;
        try
        {
            AgentEnvExeOverrideBox.Text = trimmed;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalPlaceholdersAndButtons();
        UpdateAgentEnvProbeBanner(useDraft: false);
        _ = PersistSettings(
            Loc.Format("Str_Settings_Status_AgentEnvPathSaved", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)));
    }

    private void OnHerdrOpenBehaviorSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(HerdrOpenBehaviorComboBox) is not string behavior)
        {
            return;
        }

        var normalized = HerdrOpenBehaviors.Normalize(behavior);
        if (string.Equals(normalized, _selectedHerdrOpenBehavior, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedHerdrOpenBehavior = normalized;
        var label = _selectedHerdrOpenBehavior == HerdrOpenBehaviors.NewSpace
            ? Loc.Get("Str_Settings_Terminal_HerdrOpen_NewSpace")
            : Loc.Get("Str_Settings_Terminal_HerdrOpen_ReuseSpaceTab");
        _ = PersistSettings(Loc.Format("Str_Settings_Status_HerdrOpenChanged", label));
    }

    private void UpdateTerminalSectionState()
    {
        var isClassic = _selectedTerminalHostMode == TerminalHostModes.Classic;
        var isWindowsTerminal = isClassic && _selectedClassicTerminalType == ClassicTerminalTypes.WindowsTerminal;
        var isHerdr = !isClassic && _selectedAgentTerminalEnvironment == AgentTerminalEnvironments.Herdr;

        ClassicTerminalSection.Visibility = isClassic ? Visibility.Visible : Visibility.Collapsed;
        AgentEnvSection.Visibility = isClassic ? Visibility.Collapsed : Visibility.Visible;

        WtWindowBehaviorCard.Visibility = isWindowsTerminal ? Visibility.Visible : Visibility.Collapsed;
        HerdrOpenBehaviorCard.Visibility = isHerdr ? Visibility.Visible : Visibility.Collapsed;

        AgentEnvExeOverridePlaceholder.SetResourceReference(
            TextBlock.TextProperty,
            _selectedAgentTerminalEnvironment == AgentTerminalEnvironments.Kero
                ? "Str_Settings_Terminal_KeroPath_Placeholder"
                : "Str_Settings_Terminal_HerdrPath_Placeholder");

        UpdateTerminalPlaceholdersAndButtons();
    }

    private void UpdateTerminalPlaceholdersAndButtons()
    {
        var draftClassic = ClassicTerminalExeOverrideBox.Text;
        ClassicTerminalExeOverridePlaceholder.Visibility = string.IsNullOrEmpty(draftClassic)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var classicDirty = !string.Equals(
            draftClassic.Trim(),
            GetCommittedTerminalOverride(_selectedClassicTerminalType),
            StringComparison.Ordinal);
        DiscardClassicTerminalPathButton.IsEnabled = classicDirty;
        SaveClassicTerminalPathButton.IsEnabled = classicDirty;

        var draftAgentEnv = AgentEnvExeOverrideBox.Text;
        AgentEnvExeOverridePlaceholder.Visibility = string.IsNullOrEmpty(draftAgentEnv)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var agentEnvDirty = !string.Equals(
            draftAgentEnv.Trim(),
            GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment),
            StringComparison.Ordinal);
        DiscardAgentEnvPathButton.IsEnabled = agentEnvDirty;
        SaveAgentEnvPathButton.IsEnabled = agentEnvDirty;
    }

    private void UpdateTerminalProbeBanners()
    {
        _ = UpdateClassicTerminalProbeBanner(useDraft: true);
        _ = UpdateAgentEnvProbeBanner(useDraft: true);
    }

    private TerminalHostProbeResult UpdateClassicTerminalProbeBanner(bool useDraft)
    {
        var overridePath = useDraft
            ? ClassicTerminalExeOverrideBox.Text.Trim()
            : GetCommittedTerminalOverride(_selectedClassicTerminalType);
        var probe = _terminalHostProber.LocateStandardTerminal(_selectedClassicTerminalType, overridePath);
        ApplyProbeBannerStyle(ClassicTerminalProbeBanner, ClassicTerminalProbeText, probe.Found);

        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            ClassicTerminalProbeText.Text = Loc.Format("Str_Settings_Terminal_Probe_Detected", probe.LocatedPath);
        }
        else if (probe.HasOverride)
        {
            ClassicTerminalProbeText.Text = Loc.Format(
                "Str_Settings_Terminal_Probe_OverrideNotFound",
                GetStandardTerminalDisplayName(_selectedClassicTerminalType),
                overridePath);
        }
        else if (_selectedClassicTerminalType == ClassicTerminalTypes.WindowsTerminal)
        {
            ClassicTerminalProbeText.Text = Loc.Get("Str_Settings_Terminal_Probe_WtNotFound");
        }
        else
        {
            ClassicTerminalProbeText.Text = Loc.Format(
                "Str_Settings_Terminal_Probe_NotFound",
                GetStandardTerminalDisplayName(_selectedClassicTerminalType));
        }

        return probe;
    }

    private TerminalHostProbeResult UpdateAgentEnvProbeBanner(bool useDraft)
    {
        var overridePath = useDraft
            ? AgentEnvExeOverrideBox.Text.Trim()
            : GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
        var probe = _terminalHostProber.LocateAgentEnvironment(_selectedAgentTerminalEnvironment, overridePath);
        ApplyProbeBannerStyle(AgentEnvProbeBanner, AgentEnvProbeText, probe.Found);
        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            AgentEnvProbeText.Text = Loc.Format("Str_Settings_Terminal_Probe_Detected", probe.LocatedPath);
        }
        else if (probe.HasOverride)
        {
            var overrideKey = _selectedAgentTerminalEnvironment == AgentTerminalEnvironments.Kero
                ? "Str_Settings_Terminal_Probe_KeroOverrideNotFound"
                : "Str_Settings_Terminal_Probe_HerdrOverrideNotFound";
            AgentEnvProbeText.Text = Loc.Format(overrideKey, overridePath);
        }
        else
        {
            var notFoundKey = _selectedAgentTerminalEnvironment == AgentTerminalEnvironments.Kero
                ? "Str_Settings_Terminal_Probe_KeroNotFound"
                : "Str_Settings_Terminal_Probe_HerdrNotFound";
            AgentEnvProbeText.Text = Loc.Get(notFoundKey);
        }

        return probe;
    }

    private static string GetAgentEnvDisplayName(string agentEnv) =>
        string.Equals(agentEnv, AgentTerminalEnvironments.Kero, StringComparison.OrdinalIgnoreCase)
            ? "Kero"
            : "Herdr";

    private string GetCommittedTerminalOverride(string terminalId) =>
        _committedTerminalPathOverrides.TryGetValue(terminalId, out var path) ? path : string.Empty;

    private void SetCommittedTerminalOverride(string terminalId, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _committedTerminalPathOverrides.Remove(terminalId);
        }
        else
        {
            _committedTerminalPathOverrides[terminalId] = value.Trim();
        }
    }

    private static string GetStandardTerminalDisplayName(string terminalType) => terminalType switch
    {
        ClassicTerminalTypes.WezTerm => "WezTerm",
        ClassicTerminalTypes.Alacritty => "Alacritty",
        ClassicTerminalTypes.Tabby => "Tabby",
        ClassicTerminalTypes.Conhost => Loc.Get("Str_Settings_Terminal_ClassicApp_Conhost"),
        _ => Loc.Get("Str_Settings_Terminal_ClassicApp_Wt"),
    };

    private static void ApplyProbeBannerStyle(Border banner, TextBlock text, bool isFound)
    {
        if (isFound)
        {
            banner.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            banner.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            text.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        }
        else
        {
            banner.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            banner.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            text.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
        }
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

    private void OnTerminalWindowBehaviorSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(WtWindowBehaviorComboBox) is not string behavior)
        {
            return;
        }

        var normalized = TerminalWindowBehaviors.Normalize(behavior);
        if (string.Equals(normalized, _selectedTerminalWindowBehavior, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedTerminalWindowBehavior = normalized;
        var label = _selectedTerminalWindowBehavior switch
        {
            TerminalWindowBehaviors.NewWindow => Loc.Get("Str_Settings_Terminal_WtWindow_NewWindow"),
            TerminalWindowBehaviors.SplitPane => Loc.Get("Str_Settings_Terminal_WtWindow_SplitPane"),
            _ => Loc.Get("Str_Settings_Terminal_WtWindow_NewTab"),
        };
        _ = PersistSettings(Loc.Format("Str_Settings_Status_WtWindowChanged", label));
    }

    private void OnNonInteractiveExitSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || GetSelectedComboBoxTag(NonInteractiveExitComboBox) is not string behavior)
        {
            return;
        }

        var normalized = NonInteractiveExitBehaviors.Normalize(behavior);
        if (string.Equals(normalized, _selectedNonInteractiveExitBehavior, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedNonInteractiveExitBehavior = normalized;
        var label = _selectedNonInteractiveExitBehavior switch
        {
            NonInteractiveExitBehaviors.HoldOnError => Loc.Get("Str_Settings_General_Exit_HoldOnError"),
            NonInteractiveExitBehaviors.AutoClose => Loc.Get("Str_Settings_General_Exit_AutoClose"),
            _ => Loc.Get("Str_Settings_General_Exit_AlwaysHold"),
        };
        _ = PersistSettings(Loc.Format("Str_Settings_Status_ExitChanged", label));
    }

    private static string? GetSelectedComboBoxTag(System.Windows.Controls.ComboBox comboBox) =>
        (comboBox.SelectedItem as ComboBoxItem)?.Tag as string;

    private static void SelectComboBoxByTag(System.Windows.Controls.ComboBox comboBox, string tag)
    {
        foreach (var item in comboBox.Items)
        {
            if (item is ComboBoxItem comboItem &&
                comboItem.Tag is string itemTag &&
                string.Equals(itemTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedItem = comboItem;
                return;
            }
        }

        if (comboBox.Items.Count > 0)
        {
            comboBox.SelectedIndex = 0;
        }
    }

    private void RefreshLocalizedComboBoxes()
    {
        _suppressFormEvents = true;
        try
        {
            RefreshSingleComboBox(LanguageComboBox, _selectedLanguageMode);
            RefreshSingleComboBox(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            RefreshSingleComboBox(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);
            RefreshSingleComboBox(LauncherOpacityComboBox, GetLauncherOpacityComboTag());
            RefreshSingleComboBox(ClassicTerminalTypeComboBox, _selectedClassicTerminalType);
            RefreshSingleComboBox(WtWindowBehaviorComboBox, _selectedTerminalWindowBehavior);
            RefreshSingleComboBox(NonInteractiveExitComboBox, _selectedNonInteractiveExitBehavior);
            RefreshSingleComboBox(AgentTerminalEnvComboBox, _selectedAgentTerminalEnvironment);
            RefreshSingleComboBox(HerdrOpenBehaviorComboBox, _selectedHerdrOpenBehavior);
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    // Hand-edited settings may hold a value between the preset options.
    private string GetLauncherOpacityComboTag() =>
        LauncherBackgroundOpacityLevels.SnapToOption(_selectedLauncherBackgroundOpacity).ToString(CultureInfo.InvariantCulture);

    private static void RefreshSingleComboBox(System.Windows.Controls.ComboBox comboBox, string tag)
    {
        comboBox.SelectedIndex = -1;
        SelectComboBoxByTag(comboBox, tag);
    }

    private void RefreshExplorerIntegrationStatus()
    {
        _explorerIntegrationStatus = ExplorerIntegrationService.Inspect();
        RenderExplorerIntegrationStatus();
    }

    private void RenderExplorerIntegrationStatus()
    {
        var status = _explorerIntegrationStatus ?? ExplorerIntegrationService.Inspect();
        _explorerIntegrationStatus = status;

        string badgeKey;
        string descKey;
        string bgResource;
        string borderResource;
        string fgResource;

        switch (status.State)
        {
            case ExplorerIntegrationState.Registered:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_Ready";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_Ready";
                bgResource = "SuccessBg";
                borderResource = "SuccessBorder";
                fgResource = "SuccessFg";
                break;
            case ExplorerIntegrationState.PathMismatch:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_Mismatch";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_Mismatch";
                bgResource = "WarningBg";
                borderResource = "WarningBorder";
                fgResource = "WarningFg";
                break;
            case ExplorerIntegrationState.NotRegistered:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_NotRegistered";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_NotRegistered";
                bgResource = "WarningBg";
                borderResource = "WarningBorder";
                fgResource = "WarningFg";
                break;
            default:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_MissingFiles";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_MissingFiles";
                bgResource = "NeutralBadgeBg";
                borderResource = "NeutralBadgeBorder";
                fgResource = "NeutralBadgeFg";
                break;
        }

        ExplorerIntegrationBadge.SetResourceReference(Border.BackgroundProperty, bgResource);
        ExplorerIntegrationBadge.SetResourceReference(Border.BorderBrushProperty, borderResource);
        ExplorerIntegrationBadgeText.SetResourceReference(TextBlock.ForegroundProperty, fgResource);
        ExplorerIntegrationBadgeText.Text = Loc.Get(badgeKey);
        ExplorerIntegrationDescText.Text = Loc.Get(descKey);

        RecheckExplorerIntegrationButton.IsEnabled = !_isRepairingExplorerIntegration;
        RestartExplorerButton.IsEnabled = !_isRepairingExplorerIntegration;
        RepairExplorerIntegrationButton.IsEnabled = !_isRepairingExplorerIntegration && status.CanRepair;
        RepairExplorerIntegrationButton.Content = _isRepairingExplorerIntegration
            ? Loc.Get("Str_Settings_General_ExplorerIntegration_Repairing")
            : Loc.Get(status.State == ExplorerIntegrationState.NotRegistered
                ? "Str_Settings_General_ExplorerIntegration_Register"
                : "Str_Settings_General_ExplorerIntegration_Repair");
    }

    private void OnRecheckExplorerIntegrationClick(object sender, RoutedEventArgs e)
    {
        RefreshExplorerIntegrationStatus();
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationChecked"), isError: false);
    }

    private async void OnRepairExplorerIntegrationClick(object sender, RoutedEventArgs e)
    {
        if (_isRepairingExplorerIntegration)
        {
            return;
        }

        _isRepairingExplorerIntegration = true;
        RenderExplorerIntegrationStatus();
        ShowSidebarProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationWorking"));

        var progress = new Progress<ExplorerIntegrationProgress>(update =>
        {
            if (_isRepairingExplorerIntegration)
            {
                ShowSidebarProgress(Loc.Format(
                    "Str_Settings_Status_ExplorerIntegrationWorkingProgress",
                    update.Percentage));
            }
        });

        try
        {
            var result = await ExplorerIntegrationService.RepairAsync(
                allowInProcessPackageRemoval: false,
                progress: progress);
            if (result.RequiresDetachedRepair)
            {
                ShowSidebarProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationRestarting"));
                await Task.Delay(250);
                if (ExplorerIntegrationService.TryLaunchDetachedRepair(out var launchError))
                {
                    _onRequestShutdownForRepair();
                    return;
                }

                RefreshExplorerIntegrationStatus();
                ShowSidebarStatus(
                    Loc.Format("Str_Settings_Status_ExplorerIntegrationRepairFailed", launchError ?? string.Empty),
                    isError: true);
                return;
            }

            RefreshExplorerIntegrationStatus();
            ShowExplorerRepairResultToast(result);
        }
        finally
        {
            _isRepairingExplorerIntegration = false;
            RenderExplorerIntegrationStatus();
        }
    }

    private void ShowExplorerRepairResultToast(ExplorerIntegrationRepairResult result)
    {
        if (result.Success)
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationRepaired"), isError: false);
        }
        else if (result.ErrorCode == "dev-mode-required")
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationDevMode"), isError: true);
        }
        else if (result.ErrorCode == "missing-files")
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationMissingFiles"), isError: true);
        }
        else
        {
            ShowSidebarStatus(
                Loc.Format("Str_Settings_Status_ExplorerIntegrationRepairFailed", result.ErrorDetail ?? string.Empty),
                isError: true);
        }
    }

    private void OnRestartExplorerClick(object sender, RoutedEventArgs e)
    {
        ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmTitle"),
            message: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmAction"),
            onConfirm: () => _ = RestartExplorerCoreAsync());
    }

    private async Task RestartExplorerCoreAsync()
    {
        if (_isRepairingExplorerIntegration)
        {
            return;
        }

        _isRepairingExplorerIntegration = true;
        RenderExplorerIntegrationStatus();
        ShowSidebarProgress(Loc.Get("Str_Settings_Status_ExplorerRestarting"));
        try
        {
            await ExplorerIntegrationService.RestartExplorerAsync();
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_ExplorerRestarted"), isError: false);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_ExplorerRestartFailed", exception.Message), isError: true);
        }
        finally
        {
            _isRepairingExplorerIntegration = false;
            RenderExplorerIntegrationStatus();
        }
    }

    private void OnGlobalHotkeyToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        if (!PersistSettings(Loc.Get("Str_Settings_Status_Saved")))
        {
            RefreshGlobalHotkeyStatusBadge();
            return;
        }

        ApplyHotkeyRegistrationToast(isToggleOff: GlobalHotkeyEnabledToggle.IsChecked != true);
    }

    private void OnHotkeyRecorderGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _isRecordingGlobalHotkey = true;
        _onSetHotkeyPaused(true);
        GlobalHotkeyRecorderPlaceholder.Text = Loc.Get("Str_Settings_General_Hotkey_RecordingHint");
    }

    private void OnHotkeyRecorderLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _isRecordingGlobalHotkey = false;
        _onSetHotkeyPaused(false);
        GlobalHotkeyRecorderPlaceholder.Text = Loc.Get("Str_Settings_General_Hotkey_RecorderHint");
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_draftGlobalHotkeyGesture);
    }

    private void OnHotkeyRecorderPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            Keyboard.ClearFocus();
            Focus();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        var modifiers = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows) ||
            Keyboard.IsKeyDown(Key.LWin) ||
            Keyboard.IsKeyDown(Key.RWin))
        {
            modifiers |= HotkeyModifiers.Win;
        }

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        e.Handled = true;

        if (!GlobalHotkeySpec.TryCreate(modifiers, virtualKey, out var spec) || spec is null)
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_General_Hotkey_InvalidCombo"), isError: true);
            return;
        }

        _draftGlobalHotkeyGesture = spec.CanonicalString;
        GlobalHotkeyRecorderBox.Text = spec.DisplayString;
        UpdateGlobalHotkeyControls();
    }

    private void OnDiscardGlobalHotkeyClick(object sender, RoutedEventArgs e)
    {
        _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
        UpdateGlobalHotkeyControls();
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_HotkeyDiscarded"), isError: false);
    }

    private void OnSaveGlobalHotkeyClick(object sender, RoutedEventArgs e)
    {
        _committedGlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(_draftGlobalHotkeyGesture);
        _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
        UpdateGlobalHotkeyControls();

        if (!PersistSettings(Loc.Get("Str_Settings_Status_HotkeySaved")))
        {
            RefreshGlobalHotkeyStatusBadge();
            return;
        }

        ApplyHotkeyRegistrationToast(isToggleOff: GlobalHotkeyEnabledToggle.IsChecked != true);
    }

    private void ApplyHotkeyRegistrationToast(bool isToggleOff)
    {
        RefreshGlobalHotkeyStatusBadge();
        var status = _onGetHotkeyStatus();
        if (isToggleOff)
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_Status_HotkeyDisabled"), isError: false);
            return;
        }

        var display = GlobalHotkeySpec.FormatDisplay(status.Gesture ?? _committedGlobalHotkeyGesture);
        switch (status.Status)
        {
            case HotkeyRegistrationStatusKind.Registered:
                ShowSidebarStatus(Loc.Format("Str_Settings_Status_HotkeyRegistered", display), isError: false);
                break;
            case HotkeyRegistrationStatusKind.Conflict:
                ShowSidebarStatus(Loc.Format("Str_Settings_Status_HotkeyConflict", display), isError: true);
                break;
            case HotkeyRegistrationStatusKind.InvalidGesture:
                ShowSidebarStatus(Loc.Get("Str_Settings_General_Hotkey_InvalidCombo"), isError: true);
                break;
            case HotkeyRegistrationStatusKind.Failed:
                ShowSidebarStatus(Loc.Format("Str_Settings_Status_HotkeyFailed", display), isError: true);
                break;
        }
    }

    private void RefreshGlobalHotkeyStatusBadge()
    {
        var enabled = GlobalHotkeyEnabledToggle.IsChecked == true;
        if (!enabled)
        {
            GlobalHotkeyStatusBadge.Visibility = Visibility.Collapsed;
            return;
        }

        var status = _onGetHotkeyStatus();
        GlobalHotkeyStatusBadge.Visibility = Visibility.Visible;
        if (status.Status == HotkeyRegistrationStatusKind.Registered)
        {
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            GlobalHotkeyStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
            GlobalHotkeyStatusBadgeText.Text = Loc.Get("Str_Settings_General_Hotkey_BadgeActive");
        }
        else
        {
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
            GlobalHotkeyStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
            GlobalHotkeyStatusBadgeText.Text = status.Status == HotkeyRegistrationStatusKind.Conflict
                ? Loc.Get("Str_Settings_General_Hotkey_BadgeConflict")
                : Loc.Get("Str_Settings_General_Hotkey_BadgeFailed");
        }
    }

    private void OnCaptureSelectionToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateGlobalHotkeyControls();
        _ = PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void UpdateGlobalHotkeyControls()
    {
        var isDirty = !string.Equals(
            GlobalHotkeySpec.NormalizeGesture(_draftGlobalHotkeyGesture),
            _committedGlobalHotkeyGesture,
            StringComparison.OrdinalIgnoreCase);
        DiscardGlobalHotkeyButton.IsEnabled = isDirty;
        SaveGlobalHotkeyButton.IsEnabled = isDirty;

        var captureEnabled = CaptureSelectionOnHotkeyToggle.IsChecked == true;
        AllowClipboardFallbackToggle.IsEnabled = captureEnabled;
        ClipboardFallbackRow.Opacity = captureEnabled ? 1.0 : 0.52;

        RefreshGlobalHotkeyStatusBadge();
    }

    private void OnQuickLaunchDefaultDirDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateQuickLaunchDefaultDirControls();
    }

    private void OnBrowseQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        var initialDir = QuickLaunchDefaultDirBox.Text.Trim();
        if (!System.IO.Directory.Exists(initialDir))
        {
            initialDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Loc.Get("Str_Settings_General_QuickLaunchDir_BrowseTitle"),
            InitialDirectory = initialDir,
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            QuickLaunchDefaultDirBox.Text = dialog.FolderName;
            UpdateQuickLaunchDefaultDirControls();
        }
    }

    private void OnDiscardQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateQuickLaunchDefaultDirControls();
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_QuickLaunchDirDiscarded"), isError: false);
    }

    private void OnSaveQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        var normalized = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        if (normalized is not null && !System.IO.Directory.Exists(normalized))
        {
            ShowSidebarStatus(Loc.Get("Str_Settings_General_QuickLaunchDir_NotFound"), isError: true);
            return;
        }

        _committedQuickLaunchDefaultDir = normalized;
        _suppressFormEvents = true;
        try
        {
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateQuickLaunchDefaultDirControls();
        _ = PersistSettings(Loc.Get("Str_Settings_Status_QuickLaunchDirSaved"));
    }

    private void UpdateQuickLaunchDefaultDirControls()
    {
        var draftNormalized = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        QuickLaunchDefaultDirPlaceholder.Visibility = string.IsNullOrEmpty(QuickLaunchDefaultDirBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var isDirty = !string.Equals(draftNormalized, _committedQuickLaunchDefaultDir, StringComparison.OrdinalIgnoreCase);
        DiscardQuickLaunchDefaultDirButton.IsEnabled = isDirty;
        SaveQuickLaunchDefaultDirButton.IsEnabled = isDirty;
    }

    private void RefreshEntryDefaultAgentComboBoxes()
    {
        var previousSuppress = _suppressFormEvents;
        _suppressFormEvents = true;
        try
        {
            var activeTargets = BuildActiveTargetChoices();
            PopulateEntryDefaultAgentComboBox(ExplorerDefaultTargetComboBox, activeTargets, _selectedExplorerDefaultTargetId);
            PopulateEntryDefaultAgentComboBox(QuickLaunchDefaultTargetComboBox, activeTargets, _selectedQuickLaunchDefaultTargetId);
        }
        finally
        {
            _suppressFormEvents = previousSuppress;
        }
    }

    private List<(string Id, string DisplayName)> BuildActiveTargetChoices()
    {
        var list = new List<(string Id, string DisplayName)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preset in _presets)
        {
            if (preset.Enabled && seen.Add(preset.Id))
            {
                list.Add((preset.Id, preset.DisplayName));
            }
        }

        foreach (var custom in _customTargets)
        {
            if (seen.Add(custom.Id))
            {
                list.Add((custom.Id, custom.DisplayName));
            }
        }

        return list;
    }

    private static void PopulateEntryDefaultAgentComboBox(
        System.Windows.Controls.ComboBox comboBox,
        IReadOnlyList<(string Id, string DisplayName)> activeTargets,
        string? selectedTargetId)
    {
        comboBox.Items.Clear();
        comboBox.Items.Add(new ComboBoxItem
        {
            Tag = string.Empty,
            Content = Loc.Get("Str_Settings_General_DefaultAgent_RememberLast"),
        });

        foreach (var (id, displayName) in activeTargets)
        {
            comboBox.Items.Add(new ComboBoxItem
            {
                Tag = id,
                Content = displayName,
            });
        }

        var matched = !string.IsNullOrWhiteSpace(selectedTargetId) &&
            activeTargets.Any(t => string.Equals(t.Id, selectedTargetId, StringComparison.OrdinalIgnoreCase));
        SelectComboBoxByTag(comboBox, matched ? selectedTargetId! : string.Empty);
    }

    private void OnEntryDefaultAgentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        if (ReferenceEquals(sender, ExplorerDefaultTargetComboBox))
        {
            var tag = GetSelectedComboBoxTag(ExplorerDefaultTargetComboBox);
            var next = AppSettings.NormalizeOptionalId(tag);
            if (string.Equals(next, _selectedExplorerDefaultTargetId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedExplorerDefaultTargetId = next;
            _ = PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
        }
        else if (ReferenceEquals(sender, QuickLaunchDefaultTargetComboBox))
        {
            var tag = GetSelectedComboBoxTag(QuickLaunchDefaultTargetComboBox);
            var next = AppSettings.NormalizeOptionalId(tag);
            if (string.Equals(next, _selectedQuickLaunchDefaultTargetId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedQuickLaunchDefaultTargetId = next;
            _ = PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
        }
    }

    private void OnContextMenuTitleDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateContextMenuTitleControls();
    }

    private void OnDiscardContextMenuTitleClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateContextMenuTitleControls();
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_ContextMenuTitleDiscarded"), isError: false);
    }

    private void OnSaveContextMenuTitleClick(object sender, RoutedEventArgs e)
    {
        var normalized = AppSettings.NormalizeContextMenuTitle(ContextMenuTitleBox.Text);
        if (string.Equals(normalized, AppSettings.DefaultContextMenuTitle, StringComparison.Ordinal))
        {
            normalized = null;
        }

        _committedContextMenuTitle = normalized;
        _suppressFormEvents = true;
        try
        {
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateContextMenuTitleControls();
        _ = PersistSettings(Loc.Get("Str_Settings_Status_ContextMenuTitleSaved"));
    }

    private void UpdateContextMenuTitleControls()
    {
        var draftNormalized = AppSettings.NormalizeContextMenuTitle(ContextMenuTitleBox.Text);
        if (string.Equals(draftNormalized, AppSettings.DefaultContextMenuTitle, StringComparison.Ordinal))
        {
            draftNormalized = null;
        }

        ContextMenuTitlePlaceholder.Visibility = string.IsNullOrEmpty(ContextMenuTitleBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var isDirty = !string.Equals(draftNormalized, _committedContextMenuTitle, StringComparison.Ordinal);
        DiscardContextMenuTitleButton.IsEnabled = isDirty;
        SaveContextMenuTitleButton.IsEnabled = isDirty;
    }

    private void OnGeneralToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        _ = PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnPresetFilterChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || sender is not System.Windows.Controls.RadioButton { Tag: string filterTag })
        {
            return;
        }

        var nextFilter = filterTag switch
        {
            "cli" => PresetFilterMode.Cli,
            "desktop" => PresetFilterMode.Desktop,
            _ => PresetFilterMode.All,
        };
        if (_presetFilter == nextFilter)
        {
            return;
        }

        _presetFilter = nextFilter;
        RebuildVisiblePresets(PresetsListBox.SelectedItem as EditablePresetItem);
        UpdatePresetDetail();
    }

    private void OnPresetSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePresetDetail();

    private void OnPresetToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { Tag: EditablePresetItem item } checkbox)
        {
            return;
        }

        var desired = !item.Enabled;
        if (!desired && _customTargetCount == 0 && _presets.Count(p => p.Enabled) <= 1)
        {
            checkbox.IsChecked = true;
            ShowSidebarStatus(Loc.Get("Str_Settings_Agents_Status_KeepOne"), isError: true);
            return;
        }

        item.Enabled = desired;
        checkbox.IsChecked = desired;
        RefreshEntryDefaultAgentComboBoxes();
        _ = PersistSettings(desired
            ? Loc.Format("Str_Settings_Agents_Status_Enabled", item.DisplayName)
            : Loc.Format("Str_Settings_Agents_Status_Disabled", item.DisplayName));
    }

    private void OnPresetOverrideChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents || PresetsListBox.SelectedItem is not EditablePresetItem selected)
        {
            return;
        }

        selected.UpdateDraft(PresetExeOverrideBox.Text, PresetExtraArgsBox.Text);
        UpdatePresetActionButtons(selected);
    }

    private void OnSavePresetClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected)
        {
            return;
        }

        selected.CommitDraft();
        ProbePresetItem(selected, useDraftExecutable: false);
        RenderProbeBanner(selected);

        if (PersistSettings(Loc.Format("Str_Settings_Agents_Status_SavedConfig", selected.DisplayName)))
        {
            UpdatePresetDetail();
        }
    }

    private void OnDiscardPresetClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected)
        {
            return;
        }

        selected.RevertDraft();
        ProbePresetItem(selected, useDraftExecutable: false);
        UpdatePresetDetail();
    }

    private void OnProbeSelectedPresetClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected)
        {
            return;
        }

        ProbePresetItem(selected, useDraftExecutable: true);
        RenderProbeBanner(selected);
    }

    private void OnRedetectAllPresetsClick(object sender, RoutedEventArgs e)
    {
        _targetProber.RefreshEnvironment();
        var detectedCount = 0;
        foreach (var item in _presets)
        {
            ProbePresetItem(item, useDraftExecutable: true);
            if (item.IsDetected)
            {
                detectedCount++;
            }
        }

        if (PresetsListBox.SelectedItem is EditablePresetItem selected)
        {
            RenderProbeBanner(selected);
        }

        ShowSidebarStatus(
            Loc.Format("Str_Settings_Agents_Status_DetectedCount", detectedCount, _presets.Count),
            isError: false);
    }

    private void OnMovePresetUpClick(object sender, RoutedEventArgs e)
    {
        if (_presetFilter != PresetFilterMode.All)
        {
            return;
        }

        var idx = PresetsListBox.SelectedIndex;
        if (idx <= 0 || idx >= _presets.Count)
        {
            return;
        }

        _presets.Move(idx, idx - 1);
        _visiblePresets.Move(idx, idx - 1);
        PresetsListBox.SelectedIndex = idx - 1;
        RefreshEntryDefaultAgentComboBoxes();
        UpdatePresetDetail();
        _ = PersistSettings(Loc.Get("Str_Settings_Agents_Status_OrderSaved"));
    }

    private void OnMovePresetDownClick(object sender, RoutedEventArgs e)
    {
        if (_presetFilter != PresetFilterMode.All)
        {
            return;
        }

        var idx = PresetsListBox.SelectedIndex;
        if (idx < 0 || idx >= _presets.Count - 1)
        {
            return;
        }

        _presets.Move(idx, idx + 1);
        _visiblePresets.Move(idx, idx + 1);
        PresetsListBox.SelectedIndex = idx + 1;
        RefreshEntryDefaultAgentComboBoxes();
        UpdatePresetDetail();
        _ = PersistSettings(Loc.Get("Str_Settings_Agents_Status_OrderSaved"));
    }

    private void UpdatePresetModelsDescription(EditablePresetItem selected)
    {
        if (!selected.SupportsModelSelection)
        {
            return;
        }

        if (selected.IsDesktopApp)
        {
            PresetModelsDescText.Text = Loc.Get("Str_Settings_Agents_Models_DescDesktop");
            return;
        }

        if (selected.Preset.SupportsModelSelectionInAllModes)
        {
            PresetModelsDescText.Text = Loc.Get("Str_Settings_Agents_Models_DescCliDefault");
            return;
        }

        var supportedModeLabels = selected.Preset.LaunchModes
            .Where(m => !string.IsNullOrWhiteSpace(m.ModelFlag))
            .Select(m => string.IsNullOrWhiteSpace(m.Label) ? m.Id : m.Label)
            .ToArray();
        if (supportedModeLabels.Length > 0)
        {
            var modesText = string.Join(" / ", supportedModeLabels);
            PresetModelsDescText.Text = Loc.Format("Str_Settings_Agents_Models_DescCliModes", modesText);
        }
        else
        {
            PresetModelsDescText.Text = Loc.Get("Str_Settings_Agents_Models_DescCliDefault");
        }
    }

    private void RebuildConfiguredModelsList(EditablePresetItem selected)
    {
        _configuredModels.Clear();
        var models = selected.CommittedModels;
        for (var i = 0; i < models.Count; i++)
        {
            var model = models[i];
            var shortName = ModelSelectionHelper.FormatShortDisplayName(model);
            var idHint = string.Equals(shortName, model.Id, StringComparison.Ordinal)
                ? string.Empty
                : model.Id;
            _configuredModels.Add(new ConfiguredModelRow(
                Id: model.Id,
                DisplayName: shortName,
                IdHint: idHint,
                CanMoveUp: i > 0,
                CanMoveDown: i < models.Count - 1));
        }

        PresetModelsCountText.Text = models.Count.ToString();
        PresetModelsEmptyText.Visibility = models.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PresetModelsScrollViewer.Visibility = models.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearModelsButton.Visibility = models.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelModelSync()
    {
        if (_modelSyncCts is not null)
        {
            try
            {
                _modelSyncCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            _modelSyncCts.Dispose();
            _modelSyncCts = null;
        }

        _isSyncingModels = false;
        SyncModelsButton.IsEnabled = true;
        var mode = PresetsListBox.SelectedItem is EditablePresetItem currentPreset
            ? TargetModelDiscoveryService.GetDiscoveryMode(currentPreset.Preset)
            : ModelDiscoveryMode.LocalSync;
        SyncModelsButton.Content = GetSyncButtonLabel(mode);
    }

    private static string GetSyncButtonLabel(ModelDiscoveryMode mode) =>
        mode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Get("Str_Settings_Agents_Models_PickPresets")
            : Loc.Get("Str_Settings_Agents_Models_Sync");

    private void CloseModelSyncPicker()
    {
        CancelModelSync();
        ModelSyncModalOverlay.Visibility = Visibility.Collapsed;
        _activeDiscoveryFixedGroupName = null;
        _allDiscoveredModels.Clear();
        _filteredDiscoveredGroups.Clear();
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
        ModelSyncNoMatchText.Visibility = Visibility.Collapsed;
    }

    private void RefreshFilteredDiscoveredModels()
    {
        var query = ModelSyncSearchBox.Text.Trim();
        _filteredDiscoveredGroups.Clear();

        var matchingChoices = new List<SyncModelChoice>();
        foreach (var item in _allDiscoveredModels)
        {
            if (string.IsNullOrEmpty(query) ||
                item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.ProviderName.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                matchingChoices.Add(item);
            }
        }

        if (!string.IsNullOrWhiteSpace(_activeDiscoveryFixedGroupName))
        {
            if (matchingChoices.Count > 0)
            {
                _filteredDiscoveredGroups.Add(new SyncModelGroup(_activeDiscoveryFixedGroupName, matchingChoices));
            }
        }
        else
        {
            var choiceById = matchingChoices.ToDictionary(c => c.Id, c => c, StringComparer.OrdinalIgnoreCase);
            var groups = ModelSelectionHelper.GroupByProvider(
                matchingChoices.Select(c => c.Option),
                sortProvidersAlphabetically: true,
                inferFamilyWhenUnprefixed: true);

            foreach (var group in groups)
            {
                var groupChoices = group.Models
                    .Select(m => choiceById[m.Id])
                    .ToArray();
                _filteredDiscoveredGroups.Add(new SyncModelGroup(group.Provider, groupChoices));
            }
        }

        ModelSyncNoMatchText.Visibility = _filteredDiscoveredGroups.Count == 0 && _allDiscoveredModels.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateApplySyncedModelsButtonLabel();
    }

    private void UpdateApplySyncedModelsButtonLabel()
    {
        var checkedCount = _allDiscoveredModels.Count(m => m.IsChecked);
        ApplySyncedModelsButton.Content = Loc.Format("Str_Settings_Agents_Models_ApplyCount", checkedCount);
        ModelSyncFooterHintText.Text = Loc.Format(
            "Str_Settings_Agents_Models_SelectedCount",
            checkedCount,
            _allDiscoveredModels.Count);
        foreach (var group in _filteredDiscoveredGroups)
        {
            group.NotifySelectionChanged();
        }
    }

    private async void OnSyncModelsClick(object sender, RoutedEventArgs e)
    {
        if (_isSyncingModels ||
            PresetsListBox.SelectedItem is not EditablePresetItem selected ||
            !selected.SupportsModelSelection ||
            !TargetModelDiscoveryService.CanDiscover(selected.Preset))
        {
            return;
        }

        CancelModelSync();
        _isSyncingModels = true;
        SyncModelsButton.IsEnabled = false;
        SyncModelsButton.Content = Loc.Get("Str_Settings_Agents_Models_Syncing");

        var targetId = selected.Id;
        var targetProfile = selected.Preset;
        var exeOverride = selected.DraftExecutableOverride;
        var cts = new CancellationTokenSource();
        _modelSyncCts = cts;

        ModelDiscoveryResult result;
        try
        {
            result = await _onDiscoverModels(targetProfile, exeOverride, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            result = new ModelDiscoveryResult(
                false,
                [],
                string.Empty,
                Loc.Format("Str_Settings_Agents_Models_SyncFailed", exception.Message));
        }
        finally
        {
            if (ReferenceEquals(_modelSyncCts, cts))
            {
                _modelSyncCts.Dispose();
                _modelSyncCts = null;
                _isSyncingModels = false;
                SyncModelsButton.IsEnabled = true;
                var currentMode = PresetsListBox.SelectedItem is EditablePresetItem currentPreset
                    ? TargetModelDiscoveryService.GetDiscoveryMode(currentPreset.Preset)
                    : ModelDiscoveryMode.LocalSync;
                SyncModelsButton.Content = GetSyncButtonLabel(currentMode);
            }
        }

        if (!IsLoaded || PresetsListBox.SelectedItem is not EditablePresetItem current ||
            !string.Equals(current.Id, targetId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!result.Succeeded || result.Models.Count == 0)
        {
            ShowSidebarStatus(
                result.ErrorMessage ?? Loc.Get("Str_Settings_Agents_Models_SyncEmpty"),
                isError: true);
            return;
        }

        var existingIds = current.CommittedModels
            .Select(m => m.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _activeDiscoveryFixedGroupName = string.IsNullOrWhiteSpace(result.FixedGroupName)
            ? null
            : result.FixedGroupName.Trim();
        _allDiscoveredModels.Clear();
        var hasProviderPrefixes = false;
        foreach (var model in result.Models)
        {
            var shortName = ModelSelectionHelper.FormatShortDisplayName(model);
            var innerId = ModelSelectionHelper.FormatModelIdWithoutProvider(model.Id);
            var subHint = string.Equals(shortName, innerId, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : innerId;
            if (ModelSelectionHelper.IsValidProviderModel(model.Id))
            {
                hasProviderPrefixes = true;
            }

            var groupLabel = !string.IsNullOrWhiteSpace(_activeDiscoveryFixedGroupName)
                ? _activeDiscoveryFixedGroupName!
                : ModelSelectionHelper.FormatGroupLabel(
                    model,
                    Loc.Get("Str_Settings_Agents_Models_OtherProvider"));
            _allDiscoveredModels.Add(new SyncModelChoice(
                Option: model,
                ProviderName: groupLabel,
                DisplayName: shortName,
                SubHint: subHint,
                IsChecked: existingIds.Contains(model.Id)));
        }

        var activeDiscoveryMode = TargetModelDiscoveryService.GetDiscoveryMode(current.Preset);
        ModelSyncModalTitleText.Text = activeDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Get("Str_Settings_Agents_Models_ModalTitlePresets")
            : Loc.Get("Str_Settings_Agents_Models_ModalTitle");
        ModelSyncTargetBadgeText.Text = current.DisplayName;
        ModelSyncSummaryText.Text = activeDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Format("Str_Settings_Agents_Models_PresetsSummary", result.SourceLabel, result.Models.Count)
            : Loc.Format(
                hasProviderPrefixes
                    ? "Str_Settings_Agents_Models_SyncSummary"
                    : "Str_Settings_Agents_Models_SyncSummaryGrouped",
                result.SourceLabel,
                result.Models.Count);
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
        RefreshFilteredDiscoveredModels();
        ModelSyncScrollViewer.ScrollToTop();
        ModelSyncModalOverlay.Visibility = Visibility.Visible;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ModelSyncSearchBox.Focus());
    }

    private void OnModelSyncBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        CloseModelSyncPicker();
        e.Handled = true;
    }

    private void OnModelSyncSearchChanged(object sender, TextChangedEventArgs e)
    {
        ModelSyncSearchPlaceholder.Visibility = string.IsNullOrEmpty(ModelSyncSearchBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        RefreshFilteredDiscoveredModels();
    }

    private void OnModelSyncSelectAllClick(object sender, RoutedEventArgs e)
    {
        foreach (var group in _filteredDiscoveredGroups)
        {
            foreach (var item in group.Items)
            {
                item.IsChecked = true;
            }
        }

        UpdateApplySyncedModelsButtonLabel();
    }

    private void OnModelSyncSelectNoneClick(object sender, RoutedEventArgs e)
    {
        foreach (var group in _filteredDiscoveredGroups)
        {
            foreach (var item in group.Items)
            {
                item.IsChecked = false;
            }
        }

        UpdateApplySyncedModelsButtonLabel();
    }

    private void OnToggleSyncGroupClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string providerName })
        {
            return;
        }

        var group = _filteredDiscoveredGroups.FirstOrDefault(g =>
            string.Equals(g.ProviderName, providerName, StringComparison.OrdinalIgnoreCase));
        if (group is null)
        {
            return;
        }

        var targetState = !group.AreAllChecked;
        foreach (var item in group.Items)
        {
            item.IsChecked = targetState;
        }

        UpdateApplySyncedModelsButtonLabel();
    }

    private void OnDiscoveredModelCheckChanged(object sender, RoutedEventArgs e) =>
        UpdateApplySyncedModelsButtonLabel();

    private void OnCancelSyncModelsClick(object sender, RoutedEventArgs e) =>
        CloseModelSyncPicker();

    private void OnApplySyncedModelsClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected || !selected.SupportsModelSelection)
        {
            return;
        }

        var discoveredById = _allDiscoveredModels
            .ToDictionary(c => c.Id, c => c, StringComparer.OrdinalIgnoreCase);

        var nextModels = new List<ModelOption>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Preserve existing order for models that remain checked or were manually added outside discovery
        foreach (var existing in selected.CommittedModels)
        {
            if (discoveredById.TryGetValue(existing.Id, out var choice))
            {
                if (choice.IsChecked && added.Add(choice.Option.Id))
                {
                    nextModels.Add(choice.Option);
                }
            }
            else if (added.Add(existing.Id))
            {
                nextModels.Add(existing);
            }
        }

        // Append newly checked models from discovery
        foreach (var choice in _allDiscoveredModels)
        {
            if (choice.IsChecked && added.Add(choice.Option.Id))
            {
                nextModels.Add(choice.Option);
            }
        }

        selected.SetCommittedModels(nextModels);
        CloseModelSyncPicker();
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusUpdated", selected.DisplayName, nextModels.Count));
    }

    private void OnManualModelIdTextChanged(object sender, TextChangedEventArgs e)
    {
        ManualModelIdPlaceholder.Visibility = string.IsNullOrEmpty(ManualModelIdBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnManualModelIdPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryAddManualModel();
        }
    }

    private void OnAddManualModelClick(object sender, RoutedEventArgs e) => TryAddManualModel();

    private void TryAddManualModel()
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected || !selected.SupportsModelSelection)
        {
            return;
        }

        var requireProviderPrefix = selected.Preset.RequiresProviderModelPrefix;
        var normalized = ModelSelectionHelper.NormalizeModelId(ManualModelIdBox.Text, requireProviderPrefix);
        if (string.IsNullOrEmpty(normalized))
        {
            ShowSidebarStatus(
                Loc.Get(requireProviderPrefix
                    ? "Str_Settings_Agents_Models_InvalidFormat"
                    : "Str_Settings_Agents_Models_InvalidFormatGeneral"),
                isError: true);
            ManualModelIdBox.Focus();
            return;
        }

        if (selected.CommittedModels.Any(m => string.Equals(m.Id, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Agents_Models_Duplicate", normalized), isError: true);
            return;
        }

        var updated = new List<ModelOption>(selected.CommittedModels)
        {
            new() { Id = normalized },
        };
        selected.SetCommittedModels(updated);
        ManualModelIdBox.Text = string.Empty;
        ManualModelIdPlaceholder.Visibility = Visibility.Visible;
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusAdded", ModelSelectionHelper.FormatShortDisplayName(normalized)));
    }

    private void OnMoveModelUpClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected ||
            sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var list = selected.CommittedModels.ToList();
        var idx = list.FindIndex(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
        if (idx <= 0)
        {
            return;
        }

        (list[idx - 1], list[idx]) = (list[idx], list[idx - 1]);
        selected.SetCommittedModels(list);
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusOrderSaved"));
    }

    private void OnMoveModelDownClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected ||
            sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var list = selected.CommittedModels.ToList();
        var idx = list.FindIndex(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0 || idx >= list.Count - 1)
        {
            return;
        }

        (list[idx], list[idx + 1]) = (list[idx + 1], list[idx]);
        selected.SetCommittedModels(list);
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusOrderSaved"));
    }

    private void OnRemoveModelClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected ||
            sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var list = selected.CommittedModels
            .Where(m => !string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (list.Count == selected.CommittedModels.Count)
        {
            return;
        }

        selected.SetCommittedModels(list);
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusRemoved"));
    }

    private void OnClearModelsClick(object sender, RoutedEventArgs e)
    {
        if (PresetsListBox.SelectedItem is not EditablePresetItem selected || selected.CommittedModels.Count == 0)
        {
            return;
        }

        selected.SetCommittedModels([]);
        CloseModelSyncPicker();
        RebuildConfiguredModelsList(selected);
        _ = PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusCleared", selected.DisplayName));
    }

    private void OnTemplateSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateTemplateEditor();

    private void OnTemplateFieldChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents || TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        selected.UpdateDraft(
            TemplateTriggerBox.Text,
            TemplateTitleBox.Text,
            TemplateDescriptionBox.Text,
            TemplateBodyBox.Text);
        UpdateTemplateActionButtons(selected);
    }

    private void OnAddTemplateClick(object sender, RoutedEventArgs e)
    {
        var existingDraft = _templates.FirstOrDefault(t => t.IsNewDraft);
        if (existingDraft is not null)
        {
            TemplatesListBox.SelectedItem = existingDraft;
            TemplateTriggerBox.Focus();
            TemplateTriggerBox.SelectAll();
            return;
        }

        var item = EditableTemplate.CreateNewDraft();
        _templates.Add(item);
        TemplatesListBox.SelectedItem = item;
        TemplateTriggerBox.Focus();
        TemplateTriggerBox.SelectAll();
    }

    private void OnSaveTemplateClick(object sender, RoutedEventArgs e)
    {
        if (TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        var trigger = selected.DraftTrigger.Trim();
        if (!string.IsNullOrEmpty(trigger) && !trigger.StartsWith('/'))
        {
            trigger = "/" + trigger;
        }

        if (string.IsNullOrWhiteSpace(trigger) || trigger.Length < 2 || trigger.Any(char.IsWhiteSpace))
        {
            SetTemplateValidationError(Loc.Get("Str_Settings_Templates_Err_InvalidTrigger"));
            TemplateTriggerBox.Focus();
            return;
        }

        var duplicateExists = _templates.Any(other =>
            !ReferenceEquals(other, selected) &&
            !other.IsNewDraft &&
            string.Equals(other.CommittedTrigger, trigger, StringComparison.OrdinalIgnoreCase));
        if (duplicateExists)
        {
            SetTemplateValidationError(Loc.Format("Str_Settings_Templates_Err_DuplicateTrigger", trigger));
            TemplateTriggerBox.Focus();
            return;
        }

        var body = selected.DraftBody.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(body))
        {
            SetTemplateValidationError(Loc.Get("Str_Settings_Templates_Err_EmptyBody"));
            TemplateBodyBox.Focus();
            return;
        }

        var title = string.IsNullOrWhiteSpace(selected.DraftTitle)
            ? trigger[1..]
            : selected.DraftTitle.Trim();
        var description = selected.DraftDescription.Trim();

        selected.CommitDraft(trigger, title, description, body);

        if (PersistCommittedTemplates(Loc.Format("Str_Settings_Templates_Status_Saved", trigger)))
        {
            UpdateTemplateEditor();
        }
    }

    private void OnDiscardTemplateClick(object sender, RoutedEventArgs e)
    {
        if (TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        if (selected.IsNewDraft)
        {
            var idx = _templates.IndexOf(selected);
            _templates.Remove(selected);
            TemplatesListBox.SelectedIndex = _templates.Count > 0 ? Math.Min(idx, _templates.Count - 1) : -1;
            UpdateTemplateEditor();
            return;
        }

        selected.RevertDraft();
        UpdateTemplateEditor();
    }

    private void OnMoveTemplateUpClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx <= 0 || _templates[idx].IsNewDraft)
        {
            return;
        }

        _templates.Move(idx, idx - 1);
        TemplatesListBox.SelectedIndex = idx - 1;
        UpdateTemplateEditor();
        _ = PersistCommittedTemplates(Loc.Get("Str_Settings_Templates_Status_OrderSaved"));
    }

    private void OnMoveTemplateDownClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx < 0 || idx >= _templates.Count - 1 || _templates[idx].IsNewDraft || _templates[idx + 1].IsNewDraft)
        {
            return;
        }

        _templates.Move(idx, idx + 1);
        TemplatesListBox.SelectedIndex = idx + 1;
        UpdateTemplateEditor();
        _ = PersistCommittedTemplates(Loc.Get("Str_Settings_Templates_Status_OrderSaved"));
    }

    private void OnDeleteTemplateClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx < 0)
        {
            return;
        }

        var target = _templates[idx];
        _templates.RemoveAt(idx);
        TemplatesListBox.SelectedIndex = _templates.Count > 0 ? Math.Min(idx, _templates.Count - 1) : -1;
        UpdateTemplateEditor();

        if (!target.IsNewDraft)
        {
            _ = PersistCommittedTemplates(Loc.Format("Str_Settings_Templates_Status_Deleted", target.CommittedTrigger));
        }
    }

    private void OnInsertPlaceholderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string token } || !TemplateEditorForm.IsEnabled)
        {
            return;
        }

        var caret = TemplateBodyBox.CaretIndex;
        var selectionLength = TemplateBodyBox.SelectionLength;
        TemplateBodyBox.Text = TemplateBodyBox.Text.Remove(caret, selectionLength).Insert(caret, token);
        TemplateBodyBox.CaretIndex = caret + token.Length;
        TemplateBodyBox.Focus();
    }

    private void OnOpenConfigDirectoryClick(object sender, RoutedEventArgs e) => _onOpenConfigDirectory();

    private void OnOpenLogDirectoryClick(object sender, RoutedEventArgs e) => _onOpenLogDirectory();

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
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

    private void OnOpenGitHubRepoClick(object sender, RoutedEventArgs e)
    {
        try
        {
            ReleaseUpdateService.OpenExternalUrl(ProjectLinks.RepositoryUrl);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_OpenUrlFailed", exception.Message), isError: true);
        }
    }

    private void OnOpenLatestReleaseClick(object sender, RoutedEventArgs e)
    {
        var url = string.IsNullOrWhiteSpace(_latestReleaseUrl)
            ? ProjectLinks.ReleasesUrl
            : _latestReleaseUrl;
        try
        {
            ReleaseUpdateService.OpenExternalUrl(url);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Status_OpenUrlFailed", exception.Message), isError: true);
        }
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        if (_isCheckingUpdates)
        {
            return;
        }

        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = new CancellationTokenSource();
        var ct = _updateCheckCts.Token;

        _isCheckingUpdates = true;
        RefreshUpdateControls();
        try
        {
            var outcome = await ReleaseUpdateService.CheckForUpdatesAsync(ct);
            switch (outcome.Kind)
            {
                case UpdateCheckOutcomeKind.UpdateAvailable:
                    _latestReleaseVersion = outcome.LatestVersion;
                    _latestReleaseUrl = outcome.ReleaseUrl;
                    ShowSidebarStatus(
                        Loc.Format("Str_Settings_Status_UpdateAvailable", outcome.LatestVersion ?? string.Empty),
                        isError: false);
                    break;
                case UpdateCheckOutcomeKind.UpToDate:
                    _latestReleaseVersion = null;
                    _latestReleaseUrl = null;
                    ShowSidebarStatus(
                        Loc.Format("Str_Settings_Status_UpToDate", outcome.CurrentVersion),
                        isError: false);
                    break;
                case UpdateCheckOutcomeKind.NoPublishedRelease:
                    _latestReleaseVersion = null;
                    _latestReleaseUrl = null;
                    ShowSidebarStatus(
                        Loc.Format("Str_Settings_Status_NoReleasePublished", outcome.CurrentVersion),
                        isError: false);
                    break;
                default:
                    ShowSidebarStatus(
                        Loc.Format("Str_Settings_Status_UpdateCheckFailed", outcome.ErrorMessage ?? string.Empty),
                        isError: true);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _isCheckingUpdates = false;
            RefreshUpdateControls();
        }
    }

    private void RefreshUpdateControls()
    {
        CheckUpdatesButton.IsEnabled = !_isCheckingUpdates;
        CheckUpdatesButton.Content = _isCheckingUpdates
            ? Loc.Get("Str_Settings_General_About_Checking")
            : Loc.Get("Str_Settings_General_About_CheckUpdates");

        if (!string.IsNullOrWhiteSpace(_latestReleaseVersion))
        {
            OpenLatestReleaseButton.Content = Loc.Format("Str_Settings_General_About_Download", _latestReleaseVersion);
            OpenLatestReleaseButton.Visibility = Visibility.Visible;
        }
        else
        {
            OpenLatestReleaseButton.Visibility = Visibility.Collapsed;
        }
    }

    private void OnReloadFromDiskClick(object sender, RoutedEventArgs e)
    {
        var reloaded = _onReloadFromDisk();
        LoadSnapshotIntoUi(reloaded);
        ShowSidebarStatus(Loc.Get("Str_Settings_Status_Reloaded"), isError: false);
    }

    private void OnResetTemplatesClick(object sender, RoutedEventArgs e)
    {
        ShowConfirmModal(
            title: Loc.Get("Str_Settings_Templates_ResetConfirmTitle"),
            message: Loc.Get("Str_Settings_Templates_ResetConfirmMessage"),
            actionText: Loc.Get("Str_Settings_Templates_ResetConfirmAction"),
            onConfirm: RestoreDefaultTemplates);
    }

    private void OnResetAllSettingsClick(object sender, RoutedEventArgs e)
    {
        ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ResetConfirmTitle"),
            message: Loc.Get("Str_Settings_General_ResetConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_ResetConfirmAction"),
            onConfirm: RestoreAllDefaultSettings);
    }

    private void ShowConfirmModal(string title, string message, string actionText, Action onConfirm)
    {
        _pendingConfirmAction = onConfirm;
        ConfirmModalTitleText.Text = title;
        ConfirmModalMessageText.Text = message;
        ConfirmModalActionButton.Content = actionText;
        ConfirmModalOverlay.Visibility = Visibility.Visible;
    }

    private void CloseConfirmModal()
    {
        _pendingConfirmAction = null;
        ConfirmModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnConfirmModalBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        CloseConfirmModal();
        e.Handled = true;
    }

    private void OnCancelConfirmModalClick(object sender, RoutedEventArgs e) =>
        CloseConfirmModal();

    private void OnAcceptConfirmModalClick(object sender, RoutedEventArgs e)
    {
        var action = _pendingConfirmAction;
        CloseConfirmModal();
        action?.Invoke();
    }

    private void RestoreDefaultTemplates()
    {
        try
        {
            var defaults = DefaultConfigFactory.CreateDefaultTemplates(_languageManager.EffectiveLanguage);
            _onSaveTemplates(defaults);

            _suppressFormEvents = true;
            try
            {
                _templates.Clear();
                foreach (var tpl in defaults)
                {
                    _templates.Add(EditableTemplate.FromModel(tpl));
                }

                TemplatesListBox.SelectedIndex = _templates.Count > 0 ? 0 : -1;
            }
            finally
            {
                _suppressFormEvents = false;
            }

            UpdateTemplateEditor();
            ShowSidebarStatus(Loc.Get("Str_Settings_Templates_Status_Reset"), isError: false);
        }
        catch (Exception exception)
        {
            ShowSidebarStatus(Loc.Format("Str_Settings_Templates_Status_SaveFailed", exception.Message), isError: true);
        }
    }

    private void RestoreAllDefaultSettings()
    {
        try
        {
            CloseModelSyncPicker();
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
        if (ConfirmModalOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseConfirmModal();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
            }

            return;
        }

        if (ModelSyncModalOverlay.Visibility == Visibility.Visible)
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

        if (e.Key == Key.Escape)
        {
            if (_isRecordingGlobalHotkey)
            {
                return;
            }

            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_isRecordingGlobalHotkey)
            {
                return;
            }

            if (_activeTabIndex == 0 && SavePresetButton.IsEnabled)
            {
                OnSavePresetClick(sender, e);
            }
            else if (_activeTabIndex == 1 && SaveTemplateButton.IsEnabled)
            {
                OnSaveTemplateClick(sender, e);
            }
            else if (_activeTabIndex == 2)
            {
                if (SaveGlobalHotkeyButton.IsEnabled)
                {
                    OnSaveGlobalHotkeyClick(sender, e);
                }

                if (SaveQuickLaunchDefaultDirButton.IsEnabled)
                {
                    OnSaveQuickLaunchDefaultDirClick(sender, e);
                }
            }
            else if (_activeTabIndex == 3)
            {
                if (_selectedTerminalHostMode == TerminalHostModes.Classic && SaveClassicTerminalPathButton.IsEnabled)
                {
                    OnSaveClassicTerminalPathClick(sender, e);
                }
                else if (_selectedTerminalHostMode == TerminalHostModes.AgentEnvironment && SaveAgentEnvPathButton.IsEnabled)
                {
                    OnSaveAgentEnvPathClick(sender, e);
                }
            }
            else if (_activeTabIndex == 5 && SaveContextMenuTitleButton.IsEnabled)
            {
                OnSaveContextMenuTitleClick(sender, e);
            }

            e.Handled = true;
        }
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private enum PresetFilterMode
    {
        All,
        Cli,
        Desktop,
    }

    private sealed class EditablePresetItem : INotifyPropertyChanged
    {
        private bool _enabled;
        private bool _isDetected;
        private string? _locatedPath;
        private string _committedExecutableOverride = string.Empty;
        private string _committedExtraArgsText = string.Empty;
        private string _draftExecutableOverride = string.Empty;
        private string _draftExtraArgsText = string.Empty;
        private List<ModelOption> _committedModels = [];
        private string? _lastModelId;
        private string? _lastLaunchModeId;

        public event PropertyChangedEventHandler? PropertyChanged;

        public TargetProfile Preset { get; private set; } = new();
        public string Id => Preset.Id;
        public string DisplayName => Preset.DisplayName;
        public string Description => Preset.Description;
        public string DefaultExecutable => Preset.Executable;
        public string? ProtocolScheme => Preset.ProtocolScheme;
        public bool IsDesktopApp => Preset.IsDesktopApp;
        public bool IsPrefillOnly => !Preset.LaunchCapabilities.SupportsAutoSend && Preset.LaunchCapabilities.SupportsPrefillOnOpen;
        public Visibility PrefillOnlyBadgeVisibility => IsPrefillOnly ? Visibility.Visible : Visibility.Collapsed;
        public string PrefillOnlyBadgeText => Loc.Get("Str_Settings_Agents_Badge_PrefillOnly");
        public bool SupportsModelSelection => Preset.SupportsAnyModelSelection;
        public string KindBadgeText => IsDesktopApp
            ? Loc.Get("Str_Settings_Agents_Badge_DesktopShort")
            : Loc.Get("Str_Settings_Agents_Badge_CliShort");
        public string DetailKindBadgeText => IsDesktopApp
            ? Loc.Get("Str_Settings_Agents_Badge_DesktopDetail")
            : Loc.Get("Str_Settings_Agents_Badge_CliDetail");
        public IReadOnlyList<ModelOption> CommittedModels => _committedModels;
        public string? LastModelId => _lastModelId;
        public string? LastLaunchModeId => _lastLaunchModeId;

        public void ApplyLocalizedMetadata(TargetProfile localizedPreset)
        {
            Preset = localizedPreset;
            RefreshLocalizedStrings();
        }

        public void RefreshLocalizedStrings()
        {
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(KindBadgeText));
            OnPropertyChanged(nameof(DetailKindBadgeText));
            OnPropertyChanged(nameof(PrefillOnlyBadgeText));
            OnPropertyChanged(nameof(StatusBadgeText));
        }

        public void SetCommittedModels(IReadOnlyList<ModelOption> models)
        {
            _committedModels = models.ToList();
            if (!string.IsNullOrWhiteSpace(_lastModelId) &&
                !_committedModels.Any(m => string.Equals(m.Id, _lastModelId, StringComparison.OrdinalIgnoreCase)))
            {
                _lastModelId = null;
            }
        }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value)
                {
                    return;
                }

                _enabled = value;
                OnPropertyChanged();
            }
        }

        public bool IsDetected => _isDetected;
        public string? LocatedPath => _locatedPath;

        public string CommittedExecutableOverride => _committedExecutableOverride;
        public string CommittedExtraArgsText => _committedExtraArgsText;
        public string DraftExecutableOverride => _draftExecutableOverride;
        public string DraftExtraArgsText => _draftExtraArgsText;

        public string CommittedEffectiveExecutable => string.IsNullOrWhiteSpace(_committedExecutableOverride)
            ? DefaultExecutable
            : _committedExecutableOverride.Trim();

        public string DraftEffectiveExecutable => string.IsNullOrWhiteSpace(_draftExecutableOverride)
            ? DefaultExecutable
            : _draftExecutableOverride.Trim();

        public bool IsDirty =>
            !string.Equals(_draftExecutableOverride.Trim(), _committedExecutableOverride.Trim(), StringComparison.Ordinal) ||
            !string.Equals(NormalizeNewLines(_draftExtraArgsText).Trim(), NormalizeNewLines(_committedExtraArgsText).Trim(), StringComparison.Ordinal);

        public Visibility DirtyBadgeVisibility => IsDirty ? Visibility.Visible : Visibility.Collapsed;

        public string StatusBadgeText => _isDetected
            ? Loc.Get("Str_Settings_Agents_Badge_Installed")
            : Loc.Get("Str_Settings_Agents_Badge_NotFound");

        public void UpdateDraft(string executableOverride, string extraArgsText)
        {
            _draftExecutableOverride = executableOverride;
            _draftExtraArgsText = extraArgsText;
            NotifyDraftChanged();
        }

        public void CommitDraft()
        {
            var normalizedExe = _draftExecutableOverride.Trim();
            var normalizedArgs = string.Join(
                Environment.NewLine,
                _draftExtraArgsText.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            _committedExecutableOverride = normalizedExe;
            _committedExtraArgsText = normalizedArgs;
            _draftExecutableOverride = normalizedExe;
            _draftExtraArgsText = normalizedArgs;
            NotifyDraftChanged();
        }

        public void RevertDraft()
        {
            _draftExecutableOverride = _committedExecutableOverride;
            _draftExtraArgsText = _committedExtraArgsText;
            NotifyDraftChanged();
        }

        public void UpdateDetection(bool isDetected, string? locatedPath)
        {
            _isDetected = isDetected;
            _locatedPath = locatedPath;
            OnPropertyChanged(nameof(IsDetected));
            OnPropertyChanged(nameof(LocatedPath));
            OnPropertyChanged(nameof(StatusBadgeText));
        }

        public static EditablePresetItem FromResolved(ResolvedPresetTarget resolved)
        {
            var exe = resolved.ExecutableOverride ?? string.Empty;
            var args = string.Join(Environment.NewLine, resolved.ExtraArgs ?? []);
            return new EditablePresetItem
            {
                Preset = resolved.Preset,
                _enabled = resolved.Enabled,
                _isDetected = resolved.IsDetected,
                _locatedPath = resolved.LocatedPath,
                _committedExecutableOverride = exe,
                _committedExtraArgsText = args,
                _draftExecutableOverride = exe,
                _draftExtraArgsText = args,
                _committedModels = (resolved.Models ?? []).ToList(),
                _lastModelId = resolved.LastModelId,
                _lastLaunchModeId = resolved.LastLaunchModeId,
            };
        }

        private void NotifyDraftChanged()
        {
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(DirtyBadgeVisibility));
        }

        private static string NormalizeNewLines(string text) =>
            text.Replace("\r\n", "\n", StringComparison.Ordinal);

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed class EditableTemplate : INotifyPropertyChanged
    {
        private string _committedTrigger = string.Empty;
        private string _committedTitle = string.Empty;
        private string _committedDescription = string.Empty;
        private string _committedBody = string.Empty;

        private string _draftTrigger = string.Empty;
        private string _draftTitle = string.Empty;
        private string _draftDescription = string.Empty;
        private string _draftBody = string.Empty;
        private bool _isNewDraft;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string CommittedTrigger => _committedTrigger;
        public string DraftTrigger => _draftTrigger;
        public string DraftTitle => _draftTitle;
        public string DraftDescription => _draftDescription;
        public string DraftBody => _draftBody;
        public bool IsNewDraft => _isNewDraft;

        public bool IsDirty =>
            !_isNewDraft &&
            (!string.Equals(_draftTrigger, _committedTrigger, StringComparison.Ordinal) ||
             !string.Equals(_draftTitle, _committedTitle, StringComparison.Ordinal) ||
             !string.Equals(_draftDescription, _committedDescription, StringComparison.Ordinal) ||
             !string.Equals(NormalizeNewLines(_draftBody), NormalizeNewLines(_committedBody), StringComparison.Ordinal));

        public string DisplayTrigger => string.IsNullOrWhiteSpace(_draftTrigger)
            ? Loc.Get("Str_Settings_Templates_DefaultTrigger")
            : _draftTrigger;
        public string DisplayTitle => string.IsNullOrWhiteSpace(_draftTitle)
            ? Loc.Get("Str_Settings_Templates_Untitled")
            : _draftTitle;
        public string DraftBadgeText => _isNewDraft
            ? Loc.Get("Str_Settings_Templates_Badge_Draft")
            : Loc.Get("Str_Settings_Templates_Badge_Unsaved");
        public Visibility DraftBadgeVisibility => (_isNewDraft || IsDirty) ? Visibility.Visible : Visibility.Collapsed;

        public void RefreshLocalizedStrings()
        {
            OnPropertyChanged(nameof(DisplayTrigger));
            OnPropertyChanged(nameof(DisplayTitle));
            OnPropertyChanged(nameof(DraftBadgeText));
        }

        public void UpdateDraft(string trigger, string title, string description, string body)
        {
            _draftTrigger = trigger;
            _draftTitle = title;
            _draftDescription = description;
            _draftBody = body;
            NotifyDisplayChanged();
        }

        public void CommitDraft(string normalizedTrigger, string normalizedTitle, string normalizedDescription, string normalizedBodyLf)
        {
            var bodyForUi = normalizedBodyLf.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            _committedTrigger = normalizedTrigger;
            _committedTitle = normalizedTitle;
            _committedDescription = normalizedDescription;
            _committedBody = bodyForUi;

            _draftTrigger = normalizedTrigger;
            _draftTitle = normalizedTitle;
            _draftDescription = normalizedDescription;
            _draftBody = bodyForUi;
            _isNewDraft = false;

            NotifyDisplayChanged();
        }

        public void RevertDraft()
        {
            _draftTrigger = _committedTrigger;
            _draftTitle = _committedTitle;
            _draftDescription = _committedDescription;
            _draftBody = _committedBody;
            NotifyDisplayChanged();
        }

        public PromptTemplate ToCommittedModel() => new()
        {
            Trigger = _committedTrigger,
            Title = _committedTitle,
            Description = _committedDescription,
            Template = NormalizeNewLines(_committedBody).Trim(),
        };

        public static EditableTemplate FromModel(PromptTemplate model)
        {
            var body = model.Template.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            return new EditableTemplate
            {
                _committedTrigger = model.Trigger,
                _committedTitle = model.Title,
                _committedDescription = model.Description,
                _committedBody = body,
                _draftTrigger = model.Trigger,
                _draftTitle = model.Title,
                _draftDescription = model.Description,
                _draftBody = body,
                _isNewDraft = false,
            };
        }

        public static EditableTemplate CreateNewDraft()
        {
            var defaultBody = (Loc.Get("Str_Settings_Templates_DefaultBody") + "\n{{files}}\n{{input}}")
                .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            return new EditableTemplate
            {
                _draftTrigger = Loc.Get("Str_Settings_Templates_DefaultTrigger"),
                _draftTitle = Loc.Get("Str_Settings_Templates_DefaultTitle"),
                _draftDescription = string.Empty,
                _draftBody = defaultBody,
                _isNewDraft = true,
            };
        }

        private void NotifyDisplayChanged()
        {
            OnPropertyChanged(nameof(DisplayTrigger));
            OnPropertyChanged(nameof(DisplayTitle));
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(IsNewDraft));
            OnPropertyChanged(nameof(DraftBadgeText));
            OnPropertyChanged(nameof(DraftBadgeVisibility));
        }

        private static string NormalizeNewLines(string text) =>
            text.Replace("\r\n", "\n", StringComparison.Ordinal);

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed record ConfiguredModelRow(
        string Id,
        string DisplayName,
        string IdHint,
        bool CanMoveUp,
        bool CanMoveDown);

    private sealed class SyncModelGroup : INotifyPropertyChanged
    {
        public SyncModelGroup(string providerName, IReadOnlyList<SyncModelChoice> items)
        {
            ProviderName = providerName;
            Items = items;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string ProviderName { get; }
        public IReadOnlyList<SyncModelChoice> Items { get; }
        public string CountText => Items.Count.ToString();
        public bool AreAllChecked => Items.Count > 0 && Items.All(i => i.IsChecked);
        public string ToggleGroupLabel => AreAllChecked
            ? Loc.Get("Str_Settings_Agents_Models_GroupUnselect")
            : Loc.Get("Str_Settings_Agents_Models_GroupSelect");

        public void NotifySelectionChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AreAllChecked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ToggleGroupLabel)));
        }
    }

    private sealed class SyncModelChoice : INotifyPropertyChanged
    {
        private bool _isChecked;

        public SyncModelChoice(ModelOption Option, string ProviderName, string DisplayName, string SubHint, bool IsChecked)
        {
            this.Option = Option;
            this.ProviderName = ProviderName;
            this.DisplayName = DisplayName;
            this.SubHint = SubHint;
            _isChecked = IsChecked;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ModelOption Option { get; }
        public string Id => Option.Id;
        public string ProviderName { get; }
        public string DisplayName { get; }
        public string SubHint { get; }

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked == value)
                {
                    return;
                }

                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }
    }
}
