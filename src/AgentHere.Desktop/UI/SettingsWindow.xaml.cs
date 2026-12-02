using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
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
    private readonly TargetProber _targetProber;
    private readonly Action<AppSettings> _onSaveSettings;
    private readonly Action<IReadOnlyList<PromptTemplate>> _onSaveTemplates;
    private readonly Func<LauncherConfigSnapshot> _onReloadFromDisk;
    private readonly Action _onOpenConfigDirectory;
    private readonly Func<CancellationToken, Task<ModelDiscoveryResult>> _onDiscoverOpenCodeModels;

    private readonly ObservableCollection<EditablePresetItem> _presets = [];
    private readonly ObservableCollection<EditablePresetItem> _visiblePresets = [];
    private readonly ObservableCollection<EditableTemplate> _templates = [];
    private readonly ObservableCollection<ConfiguredModelRow> _configuredModels = [];
    private readonly ObservableCollection<SyncModelGroup> _filteredDiscoveredGroups = [];
    private readonly List<SyncModelChoice> _allDiscoveredModels = [];
    private readonly DispatcherTimer _sidebarStatusClearTimer;

    private string? _lastTargetId;
    private string _selectedThemeMode = AppThemeModes.System;
    private string _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold;
    private PresetFilterMode _presetFilter = PresetFilterMode.All;
    private int _customTargetCount;
    private int _activeTabIndex;
    private bool _suppressFormEvents;
    private bool _isSyncingModels;
    private string? _activeModelSectionPresetId;
    private CancellationTokenSource? _modelSyncCts;

    internal SettingsWindow(
        LauncherConfigSnapshot initialConfig,
        string configDirectory,
        ThemeManager themeManager,
        TargetProber targetProber,
        Action<AppSettings> onSaveSettings,
        Action<IReadOnlyList<PromptTemplate>> onSaveTemplates,
        Func<LauncherConfigSnapshot> onReloadFromDisk,
        Action onOpenConfigDirectory,
        Func<CancellationToken, Task<ModelDiscoveryResult>> onDiscoverOpenCodeModels)
    {
        _configDirectory = configDirectory;
        _themeManager = themeManager;
        _targetProber = targetProber;
        _onSaveSettings = onSaveSettings;
        _onSaveTemplates = onSaveTemplates;
        _onReloadFromDisk = onReloadFromDisk;
        _onOpenConfigDirectory = onOpenConfigDirectory;
        _onDiscoverOpenCodeModels = onDiscoverOpenCodeModels;

        _sidebarStatusClearTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.6),
        };
        _sidebarStatusClearTimer.Tick += (_, _) =>
        {
            _sidebarStatusClearTimer.Stop();
            SidebarStatusBanner.Visibility = Visibility.Collapsed;
        };

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);

        PresetsListBox.ItemsSource = _visiblePresets;
        TemplatesListBox.ItemsSource = _templates;
        PresetModelsItems.ItemsSource = _configuredModels;
        DiscoveredModelGroupsItems.ItemsSource = _filteredDiscoveredGroups;
        OpenConfigDirButton.ToolTip = _configDirectory;

        _themeManager.ThemeChanged += OnThemeChanged;
        Closed += OnWindowClosed;

        LoadSnapshotIntoUi(initialConfig);
        SelectTab(0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyDwmTitleBarTheme(_themeManager.IsDark);
    }

    private void OnThemeChanged(bool isDark)
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Render, () => ApplyDwmTitleBarTheme(isDark));
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        CancelModelSync();
        _sidebarStatusClearTimer.Stop();
        _themeManager.ThemeChanged -= OnThemeChanged;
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
            _customTargetCount = snapshot.CustomTargets.Count;
            _selectedThemeMode = AppThemeModes.Normalize(snapshot.Settings.ThemeMode);
            _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(snapshot.Settings.NonInteractiveExitBehavior);

            ThemeSystemRadio.IsChecked = _selectedThemeMode == AppThemeModes.System;
            ThemeDarkRadio.IsChecked = _selectedThemeMode == AppThemeModes.Dark;
            ThemeLightRadio.IsChecked = _selectedThemeMode == AppThemeModes.Light;

            ExitAlwaysHoldRadio.IsChecked = _selectedNonInteractiveExitBehavior == NonInteractiveExitBehaviors.AlwaysHold;
            ExitHoldOnErrorRadio.IsChecked = _selectedNonInteractiveExitBehavior == NonInteractiveExitBehaviors.HoldOnError;
            ExitAutoCloseRadio.IsChecked = _selectedNonInteractiveExitBehavior == NonInteractiveExitBehaviors.AutoClose;

            HideOnDeactivateToggle.IsChecked = snapshot.Settings.HideOnDeactivate;
            ShowTrayToggle.IsChecked = snapshot.Settings.ShowTrayIcon;
            AutoStartToggle.IsChecked = snapshot.Settings.AutoStart;

            _presets.Clear();
            foreach (var preset in snapshot.BuiltInPresets)
            {
                _presets.Add(EditablePresetItem.FromResolved(preset));
            }

            UpdateFilterTabCounts();
            RebuildVisiblePresets(preferredSelection: null);

            _templates.Clear();
            foreach (var tpl in snapshot.Templates)
            {
                _templates.Add(EditableTemplate.FromModel(tpl));
            }

            if (_customTargetCount > 0)
            {
                CustomTargetsNoticeText.Text = $"已额外加载 {_customTargetCount} 个自定义 Agent，显示在发射框列表末尾。";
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
    }

    private void SelectTab(int index)
    {
        _activeTabIndex = index;

        AgentsPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        TemplatesPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        GeneralPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;

        NavAgentsButton.Tag = index == 0 ? "Active" : null;
        NavTemplatesButton.Tag = index == 1 ? "Active" : null;
        NavGeneralButton.Tag = index == 2 ? "Active" : null;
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
            ShowTrayIcon = ShowTrayToggle.IsChecked == true,
            AutoStart = AutoStartToggle.IsChecked == true,
            HideOnDeactivate = HideOnDeactivateToggle.IsChecked == true,
            ThemeMode = _selectedThemeMode,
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
            ShowSidebarStatus($"保存失败：{exception.Message}", isError: true);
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
            ShowSidebarStatus($"保存模板失败：{exception.Message}", isError: true);
            return false;
        }
    }

    private void ShowSidebarStatus(string message, bool isError)
    {
        _sidebarStatusClearTimer.Stop();
        SidebarStatusText.Text = message;
        SidebarStatusBanner.Visibility = Visibility.Visible;

        if (isError)
        {
            SidebarStatusBanner.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            SidebarStatusBanner.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
            SidebarStatusText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
        }
        else
        {
            SidebarStatusBanner.SetResourceReference(Border.BackgroundProperty, "BgElevated");
            SidebarStatusBanner.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
            SidebarStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            _sidebarStatusClearTimer.Start();
        }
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
            ? "调整在发射框列表中的显示顺序"
            : "切换到「全部」视图以调整全局排序";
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
            if (selected.IsDesktopApp)
            {
                SelectedPresetKindBadge.SetResourceReference(Border.BackgroundProperty, "DesktopBadgeBg");
                SelectedPresetKindBadge.SetResourceReference(Border.BorderBrushProperty, "DesktopBadgeBorder");
                SelectedPresetKindText.SetResourceReference(TextBlock.ForegroundProperty, "DesktopBadgeFg");
                OverrideExecutableLabel.Text = "自定义程序路径（留空自动检测）";
                PresetExtraArgsSection.Visibility = Visibility.Collapsed;
            }
            else
            {
                SelectedPresetKindBadge.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
                SelectedPresetKindBadge.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
                SelectedPresetKindText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
                OverrideExecutableLabel.Text = "自定义命令或程序路径（留空使用默认）";
                PresetExtraArgsSection.Visibility = Visibility.Visible;
            }

            PresetModelsSection.Visibility = selected.SupportsModelSelection
                ? Visibility.Visible
                : Visibility.Collapsed;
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
            SelectedPresetProbeText.Text = string.IsNullOrWhiteSpace(item.LocatedPath)
                ? "✓ 已检测到"
                : $"✓ 已检测到：{item.LocatedPath}";
        }
        else
        {
            SelectedPresetProbeBanner.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            SelectedPresetProbeBanner.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            SelectedPresetProbeText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
            if (item.IsDesktopApp)
            {
                SelectedPresetProbeText.Text = !string.IsNullOrWhiteSpace(item.DraftExecutableOverride)
                    ? "找不到指定的程序路径，请检查后重试"
                    : "未检测到本机安装；如已安装在其他位置，可在下方指定程序路径";
            }
            else
            {
                SelectedPresetProbeText.Text = $"未检测到 \"{item.DraftEffectiveExecutable}\"；如已安装，可在下方指定完整路径";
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
        DiscardTemplateButton.Content = selected.IsNewDraft ? "取消新建" : "还原";
        DiscardTemplateButton.IsEnabled = canSubmit;
        SaveTemplateButton.IsEnabled = canSubmit;
    }

    private void OnNavAgentsClick(object sender, RoutedEventArgs e) => SelectTab(0);
    private void OnNavTemplatesClick(object sender, RoutedEventArgs e) => SelectTab(1);
    private void OnNavGeneralClick(object sender, RoutedEventArgs e) => SelectTab(2);

    private void OnThemeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        _selectedThemeMode = AppThemeModes.Normalize(mode);
        _themeManager.ApplyMode(_selectedThemeMode);
        _ = PersistSettings("✓ 已切换外观主题");
    }

    private void OnNonInteractiveExitRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || sender is not System.Windows.Controls.RadioButton { Tag: string behavior })
        {
            return;
        }

        _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(behavior);
        var label = _selectedNonInteractiveExitBehavior switch
        {
            NonInteractiveExitBehaviors.HoldOnError => "仅出错时保留",
            NonInteractiveExitBehaviors.AutoClose => "自动关闭",
            _ => "始终保留",
        };
        _ = PersistSettings($"✓ 非交互结束后已设为「{label}」");
    }

    private void OnGeneralToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        _ = PersistSettings("✓ 已保存");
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
            ShowSidebarStatus("请至少保留一个启用的 Agent。", isError: true);
            return;
        }

        item.Enabled = desired;
        checkbox.IsChecked = desired;
        _ = PersistSettings(desired ? $"✓ 已启用 {item.DisplayName}" : $"✓ 已禁用 {item.DisplayName}");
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

        if (PersistSettings($"✓ 已保存 {selected.DisplayName} 配置"))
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

        ShowSidebarStatus($"已检测到 {detectedCount} / {_presets.Count} 个 Agent", isError: false);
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
        UpdatePresetDetail();
        _ = PersistSettings("✓ 已保存排序");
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
        UpdatePresetDetail();
        _ = PersistSettings("✓ 已保存排序");
    }

    private void UpdatePresetModelsDescription(EditablePresetItem selected)
    {
        if (!selected.SupportsModelSelection)
        {
            return;
        }

        if (selected.IsDesktopApp)
        {
            PresetModelsDescText.Text = "配置后可在发射框底部快速切换；未选择时跟随应用默认模型。";
            return;
        }

        var supportedModeLabels = selected.Preset.LaunchModes
            .Where(m => !string.IsNullOrWhiteSpace(m.ModelFlag))
            .Select(m => string.IsNullOrWhiteSpace(m.Label) ? m.Id : m.Label)
            .ToArray();
        if (supportedModeLabels.Length > 0)
        {
            var modesText = string.Join(" / ", supportedModeLabels);
            PresetModelsDescText.Text = $"配置后可在发射框选择模型（适用于 {modesText} 模式）；未选择时跟随默认模型。";
        }
        else
        {
            PresetModelsDescText.Text = "配置后可在发射框底部快速切换；未选择时跟随默认模型。";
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
        SyncModelsButton.Content = "从本地同步";
    }

    private void CloseModelSyncPicker()
    {
        CancelModelSync();
        ModelSyncPickerPanel.Visibility = Visibility.Collapsed;
        _allDiscoveredModels.Clear();
        _filteredDiscoveredGroups.Clear();
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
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

        var choiceById = matchingChoices.ToDictionary(c => c.Id, c => c, StringComparer.OrdinalIgnoreCase);
        var groups = ModelSelectionHelper.GroupByProvider(
            matchingChoices.Select(c => c.Option),
            sortProvidersAlphabetically: true);

        foreach (var group in groups)
        {
            var groupChoices = group.Models
                .Select(m => choiceById[m.Id])
                .ToArray();
            _filteredDiscoveredGroups.Add(new SyncModelGroup(group.Provider, groupChoices));
        }

        UpdateApplySyncedModelsButtonLabel();
    }

    private void UpdateApplySyncedModelsButtonLabel()
    {
        var checkedCount = _allDiscoveredModels.Count(m => m.IsChecked);
        ApplySyncedModelsButton.Content = $"应用选中 ({checkedCount})";
        foreach (var group in _filteredDiscoveredGroups)
        {
            group.NotifySelectionChanged();
        }
    }

    private async void OnSyncModelsClick(object sender, RoutedEventArgs e)
    {
        if (_isSyncingModels || PresetsListBox.SelectedItem is not EditablePresetItem selected || !selected.SupportsModelSelection)
        {
            return;
        }

        CancelModelSync();
        _isSyncingModels = true;
        SyncModelsButton.IsEnabled = false;
        SyncModelsButton.Content = "同步中…";

        var targetId = selected.Id;
        var cts = new CancellationTokenSource();
        _modelSyncCts = cts;

        ModelDiscoveryResult result;
        try
        {
            result = await _onDiscoverOpenCodeModels(cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            result = new ModelDiscoveryResult(false, [], string.Empty, $"同步失败：{exception.Message}");
        }
        finally
        {
            if (ReferenceEquals(_modelSyncCts, cts))
            {
                _modelSyncCts.Dispose();
                _modelSyncCts = null;
                _isSyncingModels = false;
                SyncModelsButton.IsEnabled = true;
                SyncModelsButton.Content = "从本地同步";
            }
        }

        if (!IsLoaded || PresetsListBox.SelectedItem is not EditablePresetItem current ||
            !string.Equals(current.Id, targetId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!result.Succeeded || result.Models.Count == 0)
        {
            ShowSidebarStatus(result.ErrorMessage ?? "未获取到本机可用模型。", isError: true);
            return;
        }

        var existingIds = current.CommittedModels
            .Select(m => m.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _allDiscoveredModels.Clear();
        foreach (var model in result.Models)
        {
            var shortName = ModelSelectionHelper.FormatShortDisplayName(model);
            var innerId = ModelSelectionHelper.FormatModelIdWithoutProvider(model.Id);
            var subHint = string.Equals(shortName, innerId, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : innerId;
            var provider = ModelSelectionHelper.FormatProviderHint(model.Id);
            _allDiscoveredModels.Add(new SyncModelChoice(
                Option: model,
                ProviderName: string.IsNullOrEmpty(provider) ? "其他" : provider,
                DisplayName: shortName,
                SubHint: subHint,
                IsChecked: existingIds.Contains(model.Id)));
        }

        ModelSyncSummaryText.Text = $"已从{result.SourceLabel}获取到 {result.Models.Count} 个可用模型，按 Provider 分组显示：";
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
        RefreshFilteredDiscoveredModels();
        ModelSyncPickerPanel.Visibility = Visibility.Visible;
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
        _ = PersistSettings($"✓ 已更新 {selected.DisplayName} 常用模型（{nextModels.Count} 个）");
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

        var normalized = ModelSelectionHelper.NormalizeProviderModel(ManualModelIdBox.Text);
        if (string.IsNullOrEmpty(normalized))
        {
            ShowSidebarStatus("模型格式需为 provider/model（例如 deepseek/deepseek-flash）。", isError: true);
            ManualModelIdBox.Focus();
            return;
        }

        if (selected.CommittedModels.Any(m => string.Equals(m.Id, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            ShowSidebarStatus($"模型 \"{normalized}\" 已在列表中。", isError: true);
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
        _ = PersistSettings($"✓ 已添加模型 {ModelSelectionHelper.FormatShortDisplayName(normalized)}");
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
        _ = PersistSettings("✓ 已保存模型排序");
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
        _ = PersistSettings("✓ 已保存模型排序");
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
        _ = PersistSettings("✓ 已移除模型");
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
        _ = PersistSettings($"✓ 已清空 {selected.DisplayName} 常用模型");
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
            SetTemplateValidationError("触发词无效：需以 / 开头且不含空格。");
            TemplateTriggerBox.Focus();
            return;
        }

        var duplicateExists = _templates.Any(other =>
            !ReferenceEquals(other, selected) &&
            !other.IsNewDraft &&
            string.Equals(other.CommittedTrigger, trigger, StringComparison.OrdinalIgnoreCase));
        if (duplicateExists)
        {
            SetTemplateValidationError($"触发词 \"{trigger}\" 与已有模板重复。");
            TemplateTriggerBox.Focus();
            return;
        }

        var body = selected.DraftBody.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(body))
        {
            SetTemplateValidationError("模板正文不能为空。");
            TemplateBodyBox.Focus();
            return;
        }

        var title = string.IsNullOrWhiteSpace(selected.DraftTitle)
            ? trigger[1..]
            : selected.DraftTitle.Trim();
        var description = selected.DraftDescription.Trim();

        selected.CommitDraft(trigger, title, description, body);

        if (PersistCommittedTemplates($"✓ 已保存 {trigger}"))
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
        _ = PersistCommittedTemplates("✓ 已保存模板顺序");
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
        _ = PersistCommittedTemplates("✓ 已保存模板顺序");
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
            _ = PersistCommittedTemplates($"✓ 已删除 {target.CommittedTrigger}");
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

    private void OnReloadFromDiskClick(object sender, RoutedEventArgs e)
    {
        var reloaded = _onReloadFromDisk();
        LoadSnapshotIntoUi(reloaded);
        ShowSidebarStatus("✓ 已从磁盘重读配置", isError: false);
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_activeTabIndex == 0 && SavePresetButton.IsEnabled)
            {
                OnSavePresetClick(sender, e);
            }
            else if (_activeTabIndex == 1 && SaveTemplateButton.IsEnabled)
            {
                OnSaveTemplateClick(sender, e);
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

        public TargetProfile Preset { get; init; } = new();
        public string Id => Preset.Id;
        public string DisplayName => Preset.DisplayName;
        public string Description => Preset.Description;
        public string DefaultExecutable => Preset.Executable;
        public string? ProtocolScheme => Preset.ProtocolScheme;
        public bool IsDesktopApp => Preset.IsDesktopApp;
        public bool SupportsModelSelection => Preset.SupportsAnyModelSelection;
        public string KindBadgeText => IsDesktopApp ? "桌面" : "CLI";
        public string DetailKindBadgeText => IsDesktopApp ? "桌面应用" : "终端 CLI";
        public IReadOnlyList<ModelOption> CommittedModels => _committedModels;
        public string? LastModelId => _lastModelId;
        public string? LastLaunchModeId => _lastLaunchModeId;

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

        public string StatusBadgeText => _isDetected ? "已安装" : "未检测到";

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

        public string DisplayTrigger => string.IsNullOrWhiteSpace(_draftTrigger) ? "/新模板" : _draftTrigger;
        public string DisplayTitle => string.IsNullOrWhiteSpace(_draftTitle) ? "未命名模板" : _draftTitle;
        public string DraftBadgeText => _isNewDraft ? "草稿" : "未保存";
        public Visibility DraftBadgeVisibility => (_isNewDraft || IsDirty) ? Visibility.Visible : Visibility.Collapsed;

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
            var defaultBody = "请处理以下内容：\n{{files}}\n{{input}}".Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            return new EditableTemplate
            {
                _draftTrigger = "/新模板",
                _draftTitle = "自定义模板",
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
        public string ToggleGroupLabel => AreAllChecked ? "取消本组" : "全选本组";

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
