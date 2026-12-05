using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class AgentModelsSection : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<ConfiguredModelRow> _configuredModels = [];
    private ISettingsPageHost? _host;
    private EditablePresetItem? _currentPreset;
    private string? _activeModelSectionPresetId;
    private bool _isSyncingModels;
    private CancellationTokenSource? _modelSyncCts;

    public AgentModelsSection()
    {
        InitializeComponent();
        PresetModelsItems.ItemsSource = _configuredModels;
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
    }

    internal void UpdateForPreset(EditablePresetItem? selected)
    {
        _currentPreset = selected;
        if (selected is null)
        {
            _host?.CloseModelSyncPicker();
            return;
        }

        if (!string.Equals(_activeModelSectionPresetId, selected.Id, StringComparison.OrdinalIgnoreCase))
        {
            _activeModelSectionPresetId = selected.Id;
            _host?.CloseModelSyncPicker();
            ManualModelIdBox.Text = string.Empty;
            ManualModelIdPlaceholder.Visibility = Visibility.Visible;
        }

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
    }

    internal void RefreshLocalizedText()
    {
        var selectedDiscoveryMode = _currentPreset is not null
            ? TargetModelDiscoveryService.GetDiscoveryMode(_currentPreset.Preset)
            : ModelDiscoveryMode.LocalSync;
        SyncModelsButton.Content = _isSyncingModels
            ? Loc.Get("Str_Settings_Agents_Models_Syncing")
            : GetSyncButtonLabel(selectedDiscoveryMode);
    }

    internal void CancelModelSync()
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
        var mode = _currentPreset is not null
            ? TargetModelDiscoveryService.GetDiscoveryMode(_currentPreset.Preset)
            : ModelDiscoveryMode.LocalSync;
        SyncModelsButton.Content = GetSyncButtonLabel(mode);
    }

    private static string GetSyncButtonLabel(ModelDiscoveryMode mode) =>
        mode == ModelDiscoveryMode.BuiltInPresets
            ? Loc.Get("Str_Settings_Agents_Models_PickPresets")
            : Loc.Get("Str_Settings_Agents_Models_Sync");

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

    private async void OnSyncModelsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null ||
            _isSyncingModels ||
            _currentPreset is not { } selected ||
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
            result = await _host.DiscoverModelsAsync(targetProfile, exeOverride, cts.Token);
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
                var currentMode = _currentPreset is not null
                    ? TargetModelDiscoveryService.GetDiscoveryMode(_currentPreset.Preset)
                    : ModelDiscoveryMode.LocalSync;
                SyncModelsButton.Content = GetSyncButtonLabel(currentMode);
            }
        }

        if (!IsLoaded || _currentPreset is not { } current ||
            !string.Equals(current.Id, targetId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var plan = ModelSyncPlanner.CreatePlan(
            current.CommittedModels,
            result.Succeeded,
            result.Models,
            verifiesSavedModels: TargetModelDiscoveryService.GetDiscoveryMode(current.Preset) == ModelDiscoveryMode.LocalSync);
        if (plan is null)
        {
            _host.ShowStatus(
                result.ErrorMessage ?? Loc.Get("Str_Settings_Agents_Models_SyncEmpty"),
                isError: true);
            return;
        }

        _host.OpenModelSyncPicker(current, result, plan, nextModels =>
        {
            current.SetCommittedModels(nextModels);
            RebuildConfiguredModelsList(current);
            _ = _host.PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusUpdated", current.DisplayName, nextModels.Count));
        });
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
        if (_host is null || _currentPreset is not { } selected || !selected.SupportsModelSelection)
        {
            return;
        }

        var requireProviderPrefix = selected.Preset.RequiresProviderModelPrefix;
        var normalized = ModelSelectionHelper.NormalizeModelId(ManualModelIdBox.Text, requireProviderPrefix);
        if (string.IsNullOrEmpty(normalized))
        {
            _host.ShowStatus(
                Loc.Get(requireProviderPrefix
                    ? "Str_Settings_Agents_Models_InvalidFormat"
                    : "Str_Settings_Agents_Models_InvalidFormatGeneral"),
                isError: true);
            ManualModelIdBox.Focus();
            return;
        }

        if (selected.CommittedModels.Any(m => string.Equals(m.Id, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            _host.ShowStatus(Loc.Format("Str_Settings_Agents_Models_Duplicate", normalized), isError: true);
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusAdded", ModelSelectionHelper.FormatShortDisplayName(normalized)));
    }

    private void OnMoveModelUpClick(object sender, RoutedEventArgs e)
    {
        if (_host is null ||
            _currentPreset is not { } selected ||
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
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusOrderSaved"));
    }

    private void OnMoveModelDownClick(object sender, RoutedEventArgs e)
    {
        if (_host is null ||
            _currentPreset is not { } selected ||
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
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusOrderSaved"));
    }

    private void OnRemoveModelClick(object sender, RoutedEventArgs e)
    {
        if (_host is null ||
            _currentPreset is not { } selected ||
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
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Agents_Models_StatusRemoved"));
    }

    private void OnClearModelsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _currentPreset is not { } selected || selected.CommittedModels.Count == 0)
        {
            return;
        }

        selected.SetCommittedModels([]);
        _host.CloseModelSyncPicker();
        RebuildConfiguredModelsList(selected);
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Agents_Models_StatusCleared", selected.DisplayName));
    }
}
