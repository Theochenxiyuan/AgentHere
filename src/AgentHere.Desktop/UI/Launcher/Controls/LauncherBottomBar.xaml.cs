using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class LauncherBottomBar : System.Windows.Controls.UserControl
{
    private static readonly Geometry TerminalTargetIconGeometry =
        Geometry.Parse("M2,3 L6,7 L2,11 M7.5,11 L12.5,11");
    private static readonly Geometry DesktopTargetIconGeometry =
        Geometry.Parse("M1.5,3 C1.5,2.2 2.2,1.5 3,1.5 L12,1.5 C12.8,1.5 13.5,2.2 13.5,3 L13.5,11 C13.5,11.8 12.8,12.5 12,12.5 L3,12.5 C2.2,12.5 1.5,11.8 1.5,11 Z M1.5,4.8 L13.5,4.8");

    private readonly Dictionary<string, string?> _selectedModelsByTarget = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _selectedLaunchModesByTarget = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<TargetProfile> _targets = [];
    private IReadOnlyDictionary<string, GlobalHotkeySpec> _shortcuts = LauncherShortcutMap.Defaults;
    private string _selectedTargetId = "pi";
    private string _nonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold;
    private bool _inlineOutputEnabled;
    private double _launcherBaseWidth = LauncherWidthModes.StandardWindowWidth;

    private LauncherOptionSelector<TargetOptionItem>? _targetSelector;
    private LauncherOptionSelector<LaunchModeOptionItem>? _launchModeSelector;
    private LauncherOptionSelector<ModelOptionItem>? _modelSelector;

    private Func<bool>? _hasPromptContent;
    private Action? _onTargetBeforeRebuild;
    private Action<string>? _onTargetChanged;
    private Action<string, string?>? _onLaunchModeChanged;
    private Action<string, string?>? _onModelChanged;
    private Action<LaunchMode>? _onSubmitRequested;
    private Action? _onFocusPromptRequested;

    public LauncherBottomBar()
    {
        InitializeComponent();
    }

    internal IReadOnlyList<TargetProfile> Targets => _targets;

    internal void Initialize(
        LauncherPopupCoordinator popupCoordinator,
        Func<bool> hasPromptContent,
        Action onTargetBeforeRebuild,
        Action<string> onTargetChanged,
        Action<string, string?> onLaunchModeChanged,
        Action<string, string?> onModelChanged,
        Action<LaunchMode> onSubmitRequested,
        Action onFocusPromptRequested)
    {
        _hasPromptContent = hasPromptContent;
        _onTargetBeforeRebuild = onTargetBeforeRebuild;
        _onTargetChanged = onTargetChanged;
        _onLaunchModeChanged = onLaunchModeChanged;
        _onModelChanged = onModelChanged;
        _onSubmitRequested = onSubmitRequested;
        _onFocusPromptRequested = onFocusPromptRequested;

        var targetPopup = popupCoordinator.Register(TargetDropdownPopup, TargetPopupShadowEffect);
        var launchModePopup = popupCoordinator.Register(LaunchModeDropdownPopup, LaunchModePopupShadowEffect);
        var modelPopup = popupCoordinator.Register(ModelDropdownPopup, ModelPopupShadowEffect);

        _targetSelector = new LauncherOptionSelector<TargetOptionItem>(
            triggerButton: TargetDropdownButton,
            itemsControl: TargetDropdownItems,
            popupHandle: targetPopup,
            hideWhenUnavailable: false,
            getOptionId: item => item.Id,
            isOptionSelected: item => item.IsSelected,
            buildOptions: BuildTargetOptions,
            updateTriggerVisuals: _ => UpdateTargetTriggerVisuals(),
            tryCommitSelection: TryCommitTarget,
            onSelectionCommitted: OnTargetCommitted,
            afterOptionClick: NotifyFocusPrompt);

        _launchModeSelector = new LauncherOptionSelector<LaunchModeOptionItem>(
            triggerButton: LaunchModeDropdownButton,
            itemsControl: LaunchModeDropdownItems,
            popupHandle: launchModePopup,
            hideWhenUnavailable: true,
            getOptionId: item => item.Id,
            isOptionSelected: item => item.IsSelected,
            buildOptions: BuildLaunchModeOptions,
            updateTriggerVisuals: _ => UpdateLaunchModeTriggerVisuals(),
            tryCommitSelection: TryCommitLaunchMode,
            onSelectionCommitted: OnLaunchModeCommitted,
            afterOptionClick: NotifyFocusPrompt);

        _modelSelector = new LauncherOptionSelector<ModelOptionItem>(
            triggerButton: ModelDropdownButton,
            itemsControl: ModelDropdownItems,
            popupHandle: modelPopup,
            hideWhenUnavailable: true,
            getOptionId: item => item.Id,
            isOptionSelected: item => item.IsSelected,
            buildOptions: BuildModelOptions,
            updateTriggerVisuals: _ => UpdateModelTriggerVisuals(),
            tryCommitSelection: TryCommitModel,
            onSelectionCommitted: OnModelCommitted,
            afterOptionClick: NotifyFocusPrompt);
    }

    internal void ApplyConfig(
        IReadOnlyList<TargetProfile> targets,
        string preferredTargetId,
        string nonInteractiveExitBehavior,
        bool inlineOutputEnabled,
        double launcherBaseWidth,
        IReadOnlyDictionary<string, GlobalHotkeySpec> shortcuts)
    {
        _targets = targets;
        _shortcuts = shortcuts;
        _selectedModelsByTarget.Clear();
        _selectedLaunchModesByTarget.Clear();

        foreach (var target in _targets)
        {
            var validLastModel = !string.IsNullOrWhiteSpace(target.LastModelId) &&
                target.Models.Any(m => string.Equals(m.Id, target.LastModelId, StringComparison.OrdinalIgnoreCase))
                ? target.Models.First(m => string.Equals(m.Id, target.LastModelId, StringComparison.OrdinalIgnoreCase)).Id
                : null;
            _selectedModelsByTarget[target.Id] = validLastModel;

            var resolvedMode = target.ResolveLaunchMode(target.LastLaunchModeId);
            _selectedLaunchModesByTarget[target.Id] = resolvedMode?.Id;
        }

        _selectedTargetId = preferredTargetId;
        _nonInteractiveExitBehavior = nonInteractiveExitBehavior;
        _inlineOutputEnabled = inlineOutputEnabled;
        _launcherBaseWidth = launcherBaseWidth;
        RebuildAll();
    }

    internal void SelectInitialTarget(string preferredTargetId)
    {
        if (!string.Equals(_selectedTargetId, preferredTargetId, StringComparison.OrdinalIgnoreCase))
        {
            _selectedTargetId = preferredTargetId;
            RebuildAll();
        }
    }

    /// <summary>
    /// Restores a recorded target / launch mode / model selection without persisting it as the user's last choice.
    /// Unknown modes keep the current mode; unknown or empty models fall back to the default model.
    /// </summary>
    internal bool ApplySelection(string targetId, string? launchModeId, string? modelId)
    {
        var target = _targets.FirstOrDefault(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            return false;
        }

        _selectedTargetId = target.Id;
        var mode = string.IsNullOrWhiteSpace(launchModeId)
            ? null
            : target.LaunchModes.FirstOrDefault(m => string.Equals(m.Id, launchModeId, StringComparison.OrdinalIgnoreCase));
        if (mode is not null)
        {
            _selectedLaunchModesByTarget[target.Id] = mode.Id;
        }

        _selectedModelsByTarget[target.Id] = string.IsNullOrWhiteSpace(modelId)
            ? null
            : target.Models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))?.Id;
        RebuildAll();
        return true;
    }

    internal void RebuildAll()
    {
        _targetSelector?.Rebuild();
        _launchModeSelector?.Rebuild();
        _modelSelector?.Rebuild();
        UpdateActionButtons();
        UpdateBottomBarLayout();
    }

    internal void CycleTarget(int delta) => _targetSelector?.Cycle(delta);

    internal void CycleLaunchMode(int delta) => _launchModeSelector?.Cycle(delta);

    internal void CycleModel(int delta) => _modelSelector?.Cycle(delta);

    internal void UpdateLayoutForWidth(double launcherBaseWidth)
    {
        _launcherBaseWidth = launcherBaseWidth;
        UpdateBottomBarLayout();
    }

    internal TargetProfile? GetSelectedTarget() =>
        _targets.FirstOrDefault(t =>
            string.Equals(t.Id, _selectedTargetId, StringComparison.OrdinalIgnoreCase))
        ?? _targets.FirstOrDefault();

    internal CliLaunchModeOption? GetEffectiveLaunchMode(TargetProfile? target)
    {
        if (target is null || target.LaunchModes.Count == 0)
        {
            return null;
        }

        _selectedLaunchModesByTarget.TryGetValue(target.Id, out var selectedModeId);
        return target.ResolveLaunchMode(selectedModeId);
    }

    internal string? GetEffectiveSelectedModelId(TargetProfile? target, string? launchModeId = null)
    {
        if (target is null ||
            !target.GetLaunchCapabilities(launchModeId).SupportsModelSelection ||
            target.Models.Count == 0)
        {
            return null;
        }

        if (!_selectedModelsByTarget.TryGetValue(target.Id, out var selectedId) ||
            string.IsNullOrWhiteSpace(selectedId))
        {
            return null;
        }

        var matched = target.Models.FirstOrDefault(m =>
            string.Equals(m.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        return matched?.Id;
    }

    internal void UpdateActionButtons()
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        var capabilities = target?.GetLaunchCapabilities(activeMode?.Id)
            ?? new TargetLaunchCapabilities(SupportsAutoSend: true, SupportsPrefillOnOpen: false);
        var hasContent = _hasPromptContent?.Invoke() ?? false;
        OpenAgentButton.IsEnabled = true;

        if (capabilities.SupportsAutoSend)
        {
            if (capabilities.SupportsOpenAgent)
            {
                OpenAgentButton.Visibility = Visibility.Visible;
                OpenAgentButtonText.Text = Loc.Get("Str_Launcher_Btn_OpenAgent");
                OpenAgentButton.ToolTip = hasContent
                    ? (capabilities.SupportsPrefillOnOpen
                        ? Loc.Get("Str_Launcher_OpenAgentToolTip_Prefill")
                        : Loc.Get("Str_Launcher_OpenAgentToolTip_Clipboard"))
                    : Loc.Get("Str_Launcher_OpenAgentToolTip_Direct");

                SendTaskButton.IsEnabled = hasContent;
                SendTaskButtonText.Text = Loc.Get("Str_Launcher_Btn_SendTask");
                SendTaskButton.ToolTip = hasContent
                    ? Loc.Get("Str_Launcher_SendTaskToolTip_Ready")
                    : Loc.Get("Str_Launcher_SendTaskToolTip_Empty");
            }
            else
            {
                SendTaskButton.IsEnabled = hasContent;
                SendTaskButtonText.Text = Loc.Get("Str_Launcher_Btn_RunTask");
                var exitHint = _nonInteractiveExitBehavior switch
                {
                    NonInteractiveExitBehaviors.HoldOnError => Loc.Get("Str_Launcher_ExitHint_HoldOnError"),
                    NonInteractiveExitBehaviors.AutoClose => Loc.Get("Str_Launcher_ExitHint_AutoClose"),
                    _ => Loc.Get("Str_Launcher_ExitHint_AlwaysHold"),
                };

                // With inline output on, Enter shows the result in the launcher and the hidden secondary slot
                // (Ctrl+Enter) keeps the terminal path one keystroke away.
                if (InlineOutputPolicy.UsesTerminalRunSlot(_inlineOutputEnabled, target, activeMode?.Id))
                {
                    OpenAgentButton.Visibility = Visibility.Visible;
                    OpenAgentButton.IsEnabled = hasContent;
                    OpenAgentButtonText.Text = Loc.Get("Str_Launcher_Btn_RunInTerminal");
                    OpenAgentButton.ToolTip = hasContent
                        ? Loc.Format("Str_Launcher_RunInTerminalToolTip_Ready", exitHint)
                        : Loc.Get("Str_Launcher_RunTaskToolTip_Empty");
                    SendTaskButton.ToolTip = hasContent
                        ? Loc.Get("Str_Launcher_RunTaskToolTip_Inline")
                        : Loc.Get("Str_Launcher_RunTaskToolTip_Empty");
                }
                else
                {
                    OpenAgentButton.Visibility = Visibility.Collapsed;
                    SendTaskButton.ToolTip = hasContent
                        ? Loc.Format("Str_Launcher_RunTaskToolTip_Ready", exitHint)
                        : Loc.Get("Str_Launcher_RunTaskToolTip_Empty");
                }
            }
        }
        else
        {
            OpenAgentButton.Visibility = Visibility.Collapsed;
            SendTaskButton.IsEnabled = true;
            SendTaskButtonText.Text = hasContent
                ? (capabilities.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_Btn_OpenAndPrefill")
                    : Loc.Get("Str_Launcher_Btn_CopyAndOpen"))
                : Loc.Get("Str_Launcher_Btn_OpenAgent");
            SendTaskButton.ToolTip = hasContent
                ? (capabilities.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_OpenOnlyToolTip_Prefill")
                    : Loc.Get("Str_Launcher_OpenOnlyToolTip_Clipboard"))
                : Loc.Get("Str_Launcher_OpenOnlyToolTip_Direct");
        }
    }

    private IReadOnlyList<TargetOptionItem> BuildTargetOptions()
    {
        var items = new List<TargetOptionItem>(_targets.Count);
        foreach (var target in _targets)
        {
            var isSelected = string.Equals(target.Id, _selectedTargetId, StringComparison.OrdinalIgnoreCase);
            var caps = target.LaunchCapabilities;
            string kindHint;
            if (target.IsDesktopApp)
            {
                kindHint = !caps.SupportsAutoSend
                    ? (caps.SupportsPrefillOnOpen
                        ? Loc.Get("Str_Launcher_Kind_DesktopPrefill")
                        : Loc.Get("Str_Launcher_Kind_DesktopClipboard"))
                    : Loc.Get("Str_Launcher_Kind_Desktop");
            }
            else
            {
                kindHint = !caps.SupportsAutoSend && !caps.SupportsPrefillOnOpen
                    ? Loc.Get("Str_Launcher_Kind_CliClipboard")
                    : Loc.Get("Str_Launcher_Kind_Cli");
            }

            items.Add(new TargetOptionItem(
                Id: target.Id,
                DisplayName: target.DisplayName,
                ExecutableHint: kindHint,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        return items;
    }

    private string ShortcutHint(string action) =>
        LauncherShortcutMap.GetReverse(action, _shortcuts[action]) is { } reverse
            ? $"{_shortcuts[action].CanonicalString} / {reverse.CanonicalString}"
            : _shortcuts[action].CanonicalString;

    private void UpdateTargetTriggerVisuals()
    {
        TargetDropdownButton.ToolTip = Loc.Format("Str_Launcher_TargetDropdownToolTip",
            ShortcutHint(LauncherShortcutMap.CycleTarget));
        var active = GetSelectedTarget();
        SelectedTargetNameText.Text = active?.DisplayName ?? "Agent";
        SelectedTargetIconPath.Data = active?.IsDesktopApp == true
            ? DesktopTargetIconGeometry
            : TerminalTargetIconGeometry;
    }

    private bool TryCommitTarget(string targetId)
    {
        if (string.Equals(_selectedTargetId, targetId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _selectedTargetId = targetId;
        return true;
    }

    private void OnTargetCommitted(string targetId)
    {
        _onTargetBeforeRebuild?.Invoke();
        RebuildAll();
        _onTargetChanged?.Invoke(targetId);
    }

    private IReadOnlyList<LaunchModeOptionItem>? BuildLaunchModeOptions()
    {
        var target = GetSelectedTarget();
        if (target is null || !target.HasMultipleLaunchModes)
        {
            return null;
        }

        var activeMode = GetEffectiveLaunchMode(target) ?? target.LaunchModes[0];
        var items = new List<LaunchModeOptionItem>(target.LaunchModes.Count);
        foreach (var mode in target.LaunchModes)
        {
            var isSelected = string.Equals(mode.Id, activeMode.Id, StringComparison.OrdinalIgnoreCase);
            items.Add(new LaunchModeOptionItem(
                Id: mode.Id,
                Label: string.IsNullOrWhiteSpace(mode.Label) ? mode.Id : mode.Label,
                Description: mode.Description,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        return items;
    }

    private void UpdateLaunchModeTriggerVisuals()
    {
        var target = GetSelectedTarget();
        if (target is null || !target.HasMultipleLaunchModes)
        {
            return;
        }

        var activeMode = GetEffectiveLaunchMode(target) ?? target.LaunchModes[0];
        var defaultMode = target.LaunchModes[0];
        var isDefaultMode = string.Equals(activeMode.Id, defaultMode.Id, StringComparison.OrdinalIgnoreCase);
        SelectedLaunchModeText.Text = string.IsNullOrWhiteSpace(activeMode.Label) ? activeMode.Id : activeMode.Label;
        SelectedLaunchModeText.SetResourceReference(
            TextBlock.ForegroundProperty,
            isDefaultMode ? "TextSecondary" : "TextPrimary");
        var shortcuts = ShortcutHint(LauncherShortcutMap.CycleLaunchMode);
        LaunchModeDropdownButton.ToolTip = string.IsNullOrWhiteSpace(activeMode.Description)
            ? Loc.Format("Str_Launcher_LaunchModeToolTipSimple", SelectedLaunchModeText.Text, shortcuts)
            : Loc.Format("Str_Launcher_LaunchModeToolTipDesc", SelectedLaunchModeText.Text, activeMode.Description, shortcuts);
    }

    private bool TryCommitLaunchMode(string modeId)
    {
        var target = GetSelectedTarget();
        if (target is null || !target.HasMultipleLaunchModes)
        {
            return false;
        }

        var matched = target.LaunchModes.FirstOrDefault(m =>
            string.Equals(m.Id, modeId, StringComparison.OrdinalIgnoreCase));
        if (matched is null)
        {
            return false;
        }

        var current = GetEffectiveLaunchMode(target);
        if (current is not null && string.Equals(current.Id, matched.Id, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _selectedLaunchModesByTarget[target.Id] = matched.Id;
        return true;
    }

    private void OnLaunchModeCommitted(string _)
    {
        var target = GetSelectedTarget();
        _launchModeSelector?.Rebuild();
        _modelSelector?.Rebuild();
        UpdateActionButtons();
        UpdateBottomBarLayout();
        if (target is not null && _selectedLaunchModesByTarget.TryGetValue(target.Id, out var modeId))
        {
            _onLaunchModeChanged?.Invoke(target.Id, modeId);
        }
    }

    private IReadOnlyList<ModelOptionItem>? BuildModelOptions()
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        if (target is null ||
            !target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection ||
            target.Models.Count == 0)
        {
            return null;
        }

        var activeModelId = GetEffectiveSelectedModelId(target, activeMode?.Id);
        var isDefaultSelected = string.IsNullOrEmpty(activeModelId);
        var items = new List<ModelOptionItem>(target.Models.Count + 1)
        {
            new ModelOptionItem(
                Id: string.Empty,
                DisplayName: Loc.Get("Str_Launcher_DefaultModel"),
                ProviderHint: Loc.Get("Str_Launcher_DefaultModelHint"),
                ToolTipText: Loc.Get("Str_Launcher_DefaultModelToolTip"),
                IsSelected: isDefaultSelected,
                CheckVisibility: isDefaultSelected ? Visibility.Visible : Visibility.Collapsed),
        };

        foreach (var model in target.Models)
        {
            var isSelected = !isDefaultSelected &&
                string.Equals(model.Id, activeModelId, StringComparison.OrdinalIgnoreCase);
            items.Add(new ModelOptionItem(
                Id: model.Id,
                DisplayName: ModelSelectionHelper.FormatShortDisplayName(model),
                ProviderHint: ModelSelectionHelper.FormatProviderHint(model.Id),
                ToolTipText: model.Id,
                IsSelected: isSelected,
                CheckVisibility: isSelected ? Visibility.Visible : Visibility.Collapsed));
        }

        return items;
    }

    private void UpdateModelTriggerVisuals()
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        if (target is null ||
            !target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection ||
            target.Models.Count == 0)
        {
            return;
        }

        var activeModelId = GetEffectiveSelectedModelId(target, activeMode?.Id);
        var selectedModelOption = string.IsNullOrEmpty(activeModelId)
            ? null
            : target.Models.FirstOrDefault(m => string.Equals(m.Id, activeModelId, StringComparison.OrdinalIgnoreCase));

        var shortcuts = ShortcutHint(LauncherShortcutMap.CycleModel);
        if (selectedModelOption is null)
        {
            SelectedModelNameText.Text = Loc.Get("Str_Launcher_DefaultModel");
            SelectedModelNameText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            ModelDropdownButton.ToolTip = Loc.Format("Str_Launcher_ModelCurrentDefaultToolTip", shortcuts);
        }
        else
        {
            SelectedModelNameText.Text = ModelSelectionHelper.FormatShortDisplayName(selectedModelOption);
            SelectedModelNameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            ModelDropdownButton.ToolTip = Loc.Format("Str_Launcher_ModelCurrentToolTip", selectedModelOption.Id, shortcuts);
        }
    }

    private bool TryCommitModel(string rawModelId)
    {
        var target = GetSelectedTarget();
        var activeMode = GetEffectiveLaunchMode(target);
        if (target is null || !target.GetLaunchCapabilities(activeMode?.Id).SupportsModelSelection)
        {
            return false;
        }

        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(rawModelId))
        {
            normalized = target.Models
                .FirstOrDefault(m => string.Equals(m.Id, rawModelId, StringComparison.OrdinalIgnoreCase))
                ?.Id;
        }

        var current = GetEffectiveSelectedModelId(target, activeMode?.Id);
        if (string.Equals(current, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _selectedModelsByTarget[target.Id] = normalized;
        return true;
    }

    private void OnModelCommitted(string _)
    {
        var target = GetSelectedTarget();
        _modelSelector?.Rebuild();
        UpdateActionButtons();
        UpdateBottomBarLayout();
        if (target is not null)
        {
            _selectedModelsByTarget.TryGetValue(target.Id, out var modelId);
            _onModelChanged?.Invoke(target.Id, modelId);
        }
    }

    private void UpdateBottomBarLayout()
    {
        var hasModePicker = LaunchModeDropdownButton.Visibility == Visibility.Visible;
        var hasModelPicker = ModelDropdownButton.Visibility == Visibility.Visible;
        var widthBonus = (_launcherBaseWidth - LauncherWidthModes.StandardWindowWidth) / 4;

        double targetMaxWidth;
        double modelMaxWidth;
        if (hasModePicker && hasModelPicker)
        {
            targetMaxWidth = 104;
            modelMaxWidth = 104;
        }
        else if (hasModePicker || hasModelPicker)
        {
            targetMaxWidth = 140;
            modelMaxWidth = 140;
        }
        else
        {
            targetMaxWidth = 168;
            modelMaxWidth = 140;
        }

        SelectedTargetNameText.MaxWidth = Math.Max(72, targetMaxWidth + widthBonus);
        SelectedModelNameText.MaxWidth = Math.Max(72, modelMaxWidth + widthBonus);
    }

    private void NotifyFocusPrompt() => _onFocusPromptRequested?.Invoke();

    private void OnTargetDropdownButtonClick(object sender, RoutedEventArgs e) => _targetSelector?.HandleTriggerClick();

    private void OnTargetOptionClick(object sender, RoutedEventArgs e) => _targetSelector?.HandleOptionClick(sender);

    private void OnLaunchModeDropdownButtonClick(object sender, RoutedEventArgs e) => _launchModeSelector?.HandleTriggerClick();

    private void OnLaunchModeOptionClick(object sender, RoutedEventArgs e) => _launchModeSelector?.HandleOptionClick(sender);

    private void OnModelDropdownButtonClick(object sender, RoutedEventArgs e) => _modelSelector?.HandleTriggerClick();

    private void OnModelOptionClick(object sender, RoutedEventArgs e) => _modelSelector?.HandleOptionClick(sender);

    private void OnOpenAgentButtonClick(object sender, RoutedEventArgs e) => _onSubmitRequested?.Invoke(LaunchMode.OpenAgent);

    private void OnSendTaskButtonClick(object sender, RoutedEventArgs e) => _onSubmitRequested?.Invoke(LaunchMode.SendTask);
}
