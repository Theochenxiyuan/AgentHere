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

    internal void Open(
        EditablePresetItem target,
        ModelDiscoveryResult result,
        Action<IReadOnlyList<ModelOption>> onApply)
    {
        _activeTarget = target;
        _onApplyModels = onApply;

        var existingIds = target.CommittedModels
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

        var activeDiscoveryMode = TargetModelDiscoveryService.GetDiscoveryMode(target.Preset);
        ModelSyncModalTitleText.Text = activeDiscoveryMode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Get("Str_Settings_Agents_Models_ModalTitlePresets")
            : Loc.Get("Str_Settings_Agents_Models_ModalTitle");
        ModelSyncTargetBadgeText.Text = target.DisplayName;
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
        foreach (var group in _filteredDiscoveredGroups)
        {
            group.NotifySelectionChanged();
        }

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

        UpdateApplySyncedModelsButtonLabel();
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

        var onApply = _onApplyModels;
        Close();
        Closed?.Invoke();
        onApply?.Invoke(nextModels);
    }
}
