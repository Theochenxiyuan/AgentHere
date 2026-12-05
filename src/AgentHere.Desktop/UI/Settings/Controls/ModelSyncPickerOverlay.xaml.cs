using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class ModelSyncPickerOverlay : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<SyncModelGroup> _filteredDiscoveredGroups = [];
    private readonly List<SyncModelChoice> _allDiscoveredModels = [];
    private readonly List<SyncModelChoice> _missingModels = [];
    private string? _activeDiscoveryFixedGroupName;
    private EditablePresetItem? _activeTarget;
    private Action<IReadOnlyList<ModelOption>>? _onApplyModels;

    public ModelSyncPickerOverlay()
    {
        InitializeComponent();
        DiscoveredModelGroupsItems.ItemsSource = _filteredDiscoveredGroups;
    }

    internal event Action? Closed;

    internal bool IsOpen => Visibility == Visibility.Visible;

    private IEnumerable<SyncModelChoice> AllChoices => _missingModels.Concat(_allDiscoveredModels);

    internal void Open(
        EditablePresetItem target,
        ModelDiscoveryResult result,
        ModelSyncPlan plan,
        Action<IReadOnlyList<ModelOption>> onApply)
    {
        _activeTarget = target;
        _onApplyModels = onApply;

        _activeDiscoveryFixedGroupName = string.IsNullOrWhiteSpace(result.FixedGroupName)
            ? null
            : result.FixedGroupName.Trim();
        _allDiscoveredModels.Clear();
        _missingModels.Clear();
        var hasProviderPrefixes = false;
        foreach (var model in plan.Discovered)
        {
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
                DisplayName: ModelSelectionHelper.FormatShortDisplayName(model),
                SubHint: FormatDiscoveredSubHint(model),
                IsChecked: plan.InitiallyCheckedIds.Contains(model.Id)));
        }

        foreach (var missing in plan.Missing)
        {
            var shortName = ModelSelectionHelper.FormatShortDisplayName(missing.Model);
            _missingModels.Add(new SyncModelChoice(
                Option: missing.Model,
                ProviderName: missing.Provider ?? string.Empty,
                DisplayName: shortName,
                SubHint: string.Equals(shortName, missing.Model.Id, StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : missing.Model.Id,
                IsChecked: true,
                IsProviderMissing: missing.IsProviderMissing));
        }

        var activeDiscoveryMode = TargetModelDiscoveryService.GetDiscoveryMode(target.Preset);
        ModelSyncModalTitleText.Text = activeDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Get("Str_Settings_Agents_Models_ModalTitlePresets")
            : Loc.Get("Str_Settings_Agents_Models_ModalTitle");
        ModelSyncTargetBadgeText.Text = target.DisplayName;
        ModelSyncSummaryText.Text = activeDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Format("Str_Settings_Agents_Models_PresetsSummary", result.SourceLabel, plan.Discovered.Count)
            : Loc.Format(
                hasProviderPrefixes
                    ? "Str_Settings_Agents_Models_SyncSummary"
                    : "Str_Settings_Agents_Models_SyncSummaryGrouped",
                result.SourceLabel,
                plan.Discovered.Count);
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
        RefreshFilteredDiscoveredModels();
        ModelSyncScrollViewer.ScrollToTop();
        Visibility = Visibility.Visible;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ModelSyncSearchBox.Focus());
    }

    internal void Close()
    {
        Visibility = Visibility.Collapsed;
        _activeTarget = null;
        _onApplyModels = null;
        _activeDiscoveryFixedGroupName = null;
        _allDiscoveredModels.Clear();
        _missingModels.Clear();
        _filteredDiscoveredGroups.Clear();
        ModelSyncSearchBox.Text = string.Empty;
        ModelSyncSearchPlaceholder.Visibility = Visibility.Visible;
        ModelSyncNoMatchText.Visibility = Visibility.Collapsed;
    }

    internal void UpdateShadow(bool isDark)
    {
        ModelSyncModalShadow.Opacity = isDark ? 0.55 : 0.22;
    }

    internal void RefreshLocalizedText()
    {
        if (!IsOpen)
        {
            return;
        }

        if (_activeTarget is not null)
        {
            var discoveryMode = TargetModelDiscoveryService.GetDiscoveryMode(_activeTarget.Preset);
            ModelSyncTargetBadgeText.Text = _activeTarget.DisplayName;
            ModelSyncModalTitleText.Text = discoveryMode == ModelDiscoveryMode.BuiltInPresets
                ? Loc.Get("Str_Settings_Agents_Models_ModalTitlePresets")
                : Loc.Get("Str_Settings_Agents_Models_ModalTitle");
        }

        // Group titles (including the missing-models group) are built from localized text.
        RefreshFilteredDiscoveredModels();
    }

    private static string FormatDiscoveredSubHint(ModelOption model)
    {
        var shortName = ModelSelectionHelper.FormatShortDisplayName(model);
        var innerId = ModelSelectionHelper.FormatModelIdWithoutProvider(model.Id);
        return string.Equals(shortName, innerId, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : innerId;
    }

    private static bool MatchesQuery(SyncModelChoice item, string query) =>
        string.IsNullOrEmpty(query) ||
        item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.ProviderName.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void RefreshFilteredDiscoveredModels()
    {
        var query = ModelSyncSearchBox.Text.Trim();
        _filteredDiscoveredGroups.Clear();

        var missingGroupTitle = Loc.Get("Str_Settings_Agents_Models_MissingGroup");
        var matchesMissingTitle = !string.IsNullOrEmpty(query) &&
            missingGroupTitle.Contains(query, StringComparison.OrdinalIgnoreCase);
        var matchingMissing = _missingModels
            .Where(item => matchesMissingTitle || MatchesQuery(item, query))
            .ToArray();
        if (matchingMissing.Length > 0)
        {
            _filteredDiscoveredGroups.Add(new SyncModelGroup(missingGroupTitle, matchingMissing, isMissingGroup: true));
        }

        var matchingChoices = _allDiscoveredModels
            .Where(item => MatchesQuery(item, query))
            .ToList();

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

        ModelSyncNoMatchText.Visibility = _filteredDiscoveredGroups.Count == 0 && AllChoices.Any()
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateApplySyncedModelsButtonLabel();
    }

    private void UpdateApplySyncedModelsButtonLabel()
    {
        var checkedCount = AllChoices.Count(m => m.IsChecked);
        var totalCount = _missingModels.Count + _allDiscoveredModels.Count;
        ApplySyncedModelsButton.Content = Loc.Format("Str_Settings_Agents_Models_ApplyCount", checkedCount);
        ModelSyncFooterHintText.Text = Loc.Format(
            "Str_Settings_Agents_Models_SelectedCount",
            checkedCount,
            totalCount);
        foreach (var group in _filteredDiscoveredGroups)
        {
            group.NotifySelectionChanged();
        }
    }

    private void SetFilteredChecked(bool isChecked)
    {
        foreach (var group in _filteredDiscoveredGroups)
        {
            foreach (var item in group.Items)
            {
                item.IsChecked = isChecked;
            }
        }

        UpdateApplySyncedModelsButtonLabel();
    }

    private void OnModelSyncBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        Close();
        Closed?.Invoke();
        e.Handled = true;
    }

    private void OnModelSyncSearchChanged(object sender, TextChangedEventArgs e)
    {
        ModelSyncSearchPlaceholder.Visibility = string.IsNullOrEmpty(ModelSyncSearchBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        RefreshFilteredDiscoveredModels();
    }

    private void OnModelSyncSelectAllClick(object sender, RoutedEventArgs e) => SetFilteredChecked(true);

    private void OnModelSyncSelectNoneClick(object sender, RoutedEventArgs e) => SetFilteredChecked(false);

    private void OnToggleSyncGroupClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: SyncModelGroup group } ||
            !_filteredDiscoveredGroups.Contains(group))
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

    private void OnCancelSyncModelsClick(object sender, RoutedEventArgs e)
    {
        Close();
        Closed?.Invoke();
    }

    private void OnApplySyncedModelsClick(object sender, RoutedEventArgs e)
    {
        if (_activeTarget is not { } selected || !selected.SupportsModelSelection)
        {
            return;
        }

        var nextModels = ModelSyncPlanner.MergeSelection(
            selected.CommittedModels,
            _allDiscoveredModels.Select(c => new ModelSyncSelection(c.Option, c.IsChecked)),
            _missingModels.Select(c => new ModelSyncSelection(c.Option, c.IsChecked)));

        var onApply = _onApplyModels;
        Close();
        Closed?.Invoke();
        onApply?.Invoke(nextModels);
    }
}
