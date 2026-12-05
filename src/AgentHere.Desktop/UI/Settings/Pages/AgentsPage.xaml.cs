using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class AgentsPage : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<EditablePresetItem> _presets = [];
    private readonly ObservableCollection<EditablePresetItem> _visiblePresets = [];
    private ISettingsPageHost? _host;
    private IReadOnlyList<TargetProfile> _customTargets = [];
    private int _customTargetCount;
    private PresetFilterMode _presetFilter = PresetFilterMode.All;
    private bool _suppressFormEvents;

    public AgentsPage()
    {
        InitializeComponent();
        PresetsListBox.ItemsSource = _visiblePresets;
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
        PresetModelsSection.Initialize(host);
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _suppressFormEvents = true;
        try
        {
            _customTargets = snapshot.CustomTargets;
            _customTargetCount = snapshot.CustomTargets.Count;

            _presets.Clear();
            foreach (var preset in snapshot.BuiltInPresets)
            {
                _presets.Add(EditablePresetItem.FromResolved(preset));
            }

            UpdateFilterTabCounts();
            RebuildVisiblePresets(preferredSelection: null);

            if (_customTargetCount > 0)
            {
                CustomTargetsNoticeText.Text = Loc.Format("Str_Settings_Agents_CustomTargetsNotice", _customTargetCount);
                CustomTargetsNoticeBanner.Visibility = Visibility.Visible;
            }
            else
            {
                CustomTargetsNoticeBanner.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdatePresetDetail();
    }

    internal AppSettings ApplyToSettings(AppSettings settings)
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
        var resolvedLastTargetId = !string.IsNullOrWhiteSpace(settings.LastTargetId) &&
            (_presets.Any(p => p.Enabled && string.Equals(p.Id, settings.LastTargetId, StringComparison.OrdinalIgnoreCase)) || _customTargetCount > 0)
            ? settings.LastTargetId
            : firstEnabledId;

        return settings with
        {
            LastTargetId = resolvedLastTargetId,
            Presets = presetMap,
        };
    }

    internal List<(string Id, string DisplayName)> BuildActiveTargetChoices()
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

    internal void RefreshLocalizedText(string effectiveLanguage)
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

        if (_customTargetCount > 0)
        {
            CustomTargetsNoticeText.Text = Loc.Format("Str_Settings_Agents_CustomTargetsNotice", _customTargetCount);
        }

        PresetModelsSection.RefreshLocalizedText();
        UpdatePresetDetail();
    }

    internal void CancelModelSync() => PresetModelsSection.CancelModelSync();

    internal void SelectPresetById(string presetId)
    {
        var match = _presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return;
        }

        if (!_visiblePresets.Contains(match))
        {
            _presetFilter = PresetFilterMode.All;
            FilterAllRadio.IsChecked = true;
            RebuildVisiblePresets(match);
        }
        else
        {
            PresetsListBox.SelectedItem = match;
        }

        PresetsListBox.ScrollIntoView(match);
        UpdatePresetDetail();
        PresetExeOverrideBox.Focus();
    }

    internal int EnablePresetsById(IEnumerable<string> presetIds)
    {
        if (_host is null)
        {
            return 0;
        }

        var idSet = new HashSet<string>(presetIds, StringComparer.OrdinalIgnoreCase);
        var enabledItems = new List<EditablePresetItem>();

        foreach (var item in _presets)
        {
            if (idSet.Contains(item.Id) && !item.Enabled)
            {
                item.Enabled = true;
                ProbePresetItem(item, useDraftExecutable: false);
                enabledItems.Add(item);
            }
        }

        if (enabledItems.Count == 0)
        {
            return 0;
        }

        _host.NotifyAvailableTargetsChanged();
        UpdatePresetDetail();

        var message = enabledItems.Count == 1
            ? Loc.Format("Str_Settings_Agents_Status_Enabled", enabledItems[0].DisplayName)
            : Loc.Format("Str_Health_Status_EnabledMany", enabledItems.Count);
        _ = _host.PersistSettings(message);
        return enabledItems.Count;
    }

    internal void TryHandleSaveShortcut()
    {
        if (SavePresetButton.IsEnabled)
        {
            OnSavePresetClick(this, new RoutedEventArgs());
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
                PresetModelsSection.UpdateForPreset(null);
                SelectedPresetProbeBanner.Visibility = Visibility.Collapsed;
                DiscardPresetButton.IsEnabled = false;
                SavePresetButton.IsEnabled = false;
                return;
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
            PresetModelsSection.UpdateForPreset(selected);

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
        SettingsUiHelpers.ApplyProbeBannerStyle(SelectedPresetProbeBanner, SelectedPresetProbeText, item.IsDetected);
        if (item.IsDetected)
        {
            SelectedPresetProbeText.Text = !string.IsNullOrWhiteSpace(item.LocatedPath)
                ? Loc.Format("Str_Settings_Agents_Probe_DetectedPath", item.LocatedPath)
                : !string.IsNullOrWhiteSpace(item.ProtocolScheme)
                    ? Loc.Format("Str_Settings_Agents_Probe_DetectedProtocol", item.ProtocolScheme)
                    : Loc.Get("Str_Settings_Agents_Probe_Detected");
        }
        else if (item.IsDesktopApp)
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

    private void ProbePresetItem(EditablePresetItem item, bool useDraftExecutable)
    {
        if (_host is null)
        {
            return;
        }

        var exeOverride = useDraftExecutable ? item.DraftExecutableOverride : item.CommittedExecutableOverride;
        var probe = _host.TargetProber.Probe(item.Preset, exeOverride);
        item.UpdateDetection(probe.Found, probe.LocatedPath);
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
        if (_host is null || sender is not System.Windows.Controls.CheckBox { Tag: EditablePresetItem item } checkbox)
        {
            return;
        }

        var desired = !item.Enabled;
        if (!desired && _customTargetCount == 0 && _presets.Count(p => p.Enabled) <= 1)
        {
            checkbox.IsChecked = true;
            _host.ShowStatus(Loc.Get("Str_Settings_Agents_Status_KeepOne"), isError: true);
            return;
        }

        item.Enabled = desired;
        checkbox.IsChecked = desired;
        _host.NotifyAvailableTargetsChanged();
        _ = _host.PersistSettings(desired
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
        if (_host is null || PresetsListBox.SelectedItem is not EditablePresetItem selected)
        {
            return;
        }

        selected.CommitDraft();
        ProbePresetItem(selected, useDraftExecutable: false);
        RenderProbeBanner(selected);

        if (_host.PersistSettings(Loc.Format("Str_Settings_Agents_Status_SavedConfig", selected.DisplayName)))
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

    private void OnOpenEnvironmentHealthClick(object sender, RoutedEventArgs e) =>
        _host?.OpenEnvironmentHealth();

    private void OnRedetectAllPresetsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _host.TargetProber.RefreshEnvironment();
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

        _host.ShowStatus(
            Loc.Format("Str_Settings_Agents_Status_DetectedCount", detectedCount, _presets.Count),
            isError: false);
    }

    private void OnMovePresetUpClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _presetFilter != PresetFilterMode.All)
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
        _host.NotifyAvailableTargetsChanged();
        UpdatePresetDetail();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Agents_Status_OrderSaved"));
    }

    private void OnMovePresetDownClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _presetFilter != PresetFilterMode.All)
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
        _host.NotifyAvailableTargetsChanged();
        UpdatePresetDetail();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Agents_Status_OrderSaved"));
    }
}
