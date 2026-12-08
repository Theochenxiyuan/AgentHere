using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class OnboardingWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DarkCaptionColorRef = 0x00161617;
    private const int LightCaptionColorRef = 0x00F3F4F6;

    private readonly ThemeManager _themeManager;
    private readonly LanguageManager _languageManager;
    private readonly UiScaleManager _uiScaleManager;
    private readonly EnvironmentHealthService _healthService;
    private readonly Func<LauncherConfigSnapshot> _getSnapshot;
    private readonly Action<AppSettings> _onSaveSettings;
    private readonly Func<HotkeyRegistrationResult> _getHotkeyStatus;
    private readonly Action<bool> _onSetHotkeyPaused;
    private readonly Action<string?> _onTryLauncher;
    private readonly Action<int> _onOpenSettingsSection;

    private readonly ObservableCollection<AgentChoiceItem> _desktopAgentChoices = [];
    private readonly ObservableCollection<AgentChoiceItem> _cliAgentChoices = [];
    private readonly List<TerminalChoiceItem> _terminalChoices = [];

    private CancellationTokenSource? _scanCts;
    private EnvironmentHealthReport? _report;
    private int _stepIndex;
    private bool _suppressTerminalSelection;
    private bool _suppressDefaultDirEvents;
    private bool _hasDefaultDirError;
    private bool _hasUserEditedSelections;
    private bool _isRecordingHotkey;
    private System.Windows.Size _baseWindowSize;
    private System.Windows.Size _baseMinWindowSize;
    private double _appliedUiScale = 1d;

    internal OnboardingWindow(
        ThemeManager themeManager,
        LanguageManager languageManager,
        UiScaleManager uiScaleManager,
        EnvironmentHealthService healthService,
        Func<LauncherConfigSnapshot> getSnapshot,
        Action<AppSettings> onSaveSettings,
        Func<HotkeyRegistrationResult> getHotkeyStatus,
        Action<bool> onSetHotkeyPaused,
        Action<string?> onTryLauncher,
        Action<int> onOpenSettingsSection)
    {
        _themeManager = themeManager;
        _languageManager = languageManager;
        _uiScaleManager = uiScaleManager;
        _healthService = healthService;
        _getSnapshot = getSnapshot;
        _onSaveSettings = onSaveSettings;
        _getHotkeyStatus = getHotkeyStatus;
        _onSetHotkeyPaused = onSetHotkeyPaused;
        _onTryLauncher = onTryLauncher;
        _onOpenSettingsSection = onOpenSettingsSection;

        InitializeComponent();
        Icon = AppIconFactory.CreateWpfIcon(32);
        DesktopAgentChoicesItems.ItemsSource = _desktopAgentChoices;
        CliAgentChoicesItems.ItemsSource = _cliAgentChoices;

        _baseWindowSize = new System.Windows.Size(Width, Height);
        _baseMinWindowSize = new System.Windows.Size(MinWidth, MinHeight);
        _appliedUiScale = _uiScaleManager.Scale;
        OnboardingRootGrid.LayoutTransform = UiScaleManager.CreateTransform(_appliedUiScale);
        ApplyScaledWindowSize(_appliedUiScale);

        _themeManager.ThemeChanged += OnThemeChanged;
        _languageManager.LanguageChanged += OnLanguageChanged;
        _uiScaleManager.ScaleChanged += OnUiScaleChanged;
        Closed += OnWindowClosed;

        RenderStep();
        _ = RunScanAsync(refreshEnvironment: true);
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

    private void OnLanguageChanged(string _)
    {
        RenderStep();
        if (_report is not null)
        {
            RenderScanResult(_report, preserveUserChoices: true);
        }
    }

    private void OnUiScaleChanged(double scale)
    {
        if (Math.Abs(scale - _appliedUiScale) < 0.001)
        {
            return;
        }

        _appliedUiScale = scale;
        OnboardingRootGrid.LayoutTransform = UiScaleManager.CreateTransform(scale);
        ApplyScaledWindowSize(scale);
    }

    private void ApplyScaledWindowSize(double scale)
    {
        var workArea = SystemParameters.WorkArea;
        var maxWidth = Math.Max(360, workArea.Width - 32);
        var maxHeight = Math.Max(360, workArea.Height - 32);
        MinWidth = Math.Min(_baseMinWindowSize.Width * scale, maxWidth);
        MinHeight = Math.Min(_baseMinWindowSize.Height * scale, maxHeight);
        Width = Math.Min(_baseWindowSize.Width * scale, maxWidth);
        Height = Math.Min(_baseWindowSize.Height * scale, maxHeight);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _onSetHotkeyPaused(false);
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = null;

        _themeManager.ThemeChanged -= OnThemeChanged;
        _languageManager.LanguageChanged -= OnLanguageChanged;
        _uiScaleManager.ScaleChanged -= OnUiScaleChanged;
        OnboardingStateStore.MarkCompleted();
    }

    private async Task RunScanAsync(bool refreshEnvironment)
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        var cts = new CancellationTokenSource();
        _scanCts = cts;

        RescanButton.IsEnabled = false;
        ScanSummaryText.Text = Loc.Get("Str_Health_Scanning");
        if (_report is null)
        {
            Step1ScanningText.Visibility = Visibility.Visible;
            AgentsScrollViewer.Visibility = Visibility.Collapsed;
        }

        try
        {
            var snapshot = _getSnapshot();
            var report = await _healthService.ScanAsync(snapshot, refreshEnvironment, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            _report = report;
            RenderScanResult(report, preserveUserChoices: _hasUserEditedSelections);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            if (!cts.IsCancellationRequested)
            {
                ScanSummaryText.Text = Loc.Format("Str_Health_ScanFailed", exception.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(_scanCts, cts))
            {
                RescanButton.IsEnabled = true;
                Step1ScanningText.Visibility = Visibility.Collapsed;
                AgentsScrollViewer.Visibility = Visibility.Visible;
            }
        }
    }

    private IEnumerable<AgentChoiceItem> AllAgentChoices => _desktopAgentChoices.Concat(_cliAgentChoices);

    private bool HasSelectedCliAgent() => _cliAgentChoices.Any(c => c.IsSelected);

    private void RenderScanResult(EnvironmentHealthReport report, bool preserveUserChoices)
    {
        var previousSelected = preserveUserChoices
            ? AllAgentChoices.Where(c => c.IsSelected).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;

        var terminalSummary = report.RecommendedTerminal is { } recTerm
            ? Loc.Format("Str_Health_Summary_TerminalReady", recTerm.DisplayName)
            : Loc.Get("Str_Health_Summary_TerminalMissing");

        ScanSummaryText.Text = report.HasAnyDetectedAgent
            ? Loc.Format(
                "Str_Health_Summary_Detected",
                report.DetectedDesktopAgentsCount,
                report.DetectedCliAgentsCount,
                terminalSummary)
            : Loc.Format("Str_Health_Summary_None", terminalSummary);

        NoAgentsNotice.Visibility = report.HasAnyDetectedAgent ? Visibility.Collapsed : Visibility.Visible;

        _desktopAgentChoices.Clear();
        _cliAgentChoices.Clear();
        var orderedAgents = report.Agents
            .Where(a => !a.IsCustom)
            .OrderByDescending(a => a.IsDetected)
            .ThenByDescending(a => a.Enabled);

        foreach (var agent in orderedAgents)
        {
            var isSelected = previousSelected is not null
                ? previousSelected.Contains(agent.Id)
                : (report.HasAnyDetectedAgent ? agent.IsDetected : agent.Enabled);

            string subtitle;
            if (agent.IsDetected)
            {
                subtitle = !string.IsNullOrWhiteSpace(agent.LocatedPath)
                    ? agent.LocatedPath!
                    : !string.IsNullOrWhiteSpace(agent.ProtocolScheme)
                        ? Loc.Format("Str_Health_Detail_ProtocolRegistered", agent.ProtocolScheme)
                        : Loc.Get("Str_Health_Detail_Available");
            }
            else if (agent.IsDesktopApp)
            {
                subtitle = Loc.Get("Str_Health_Detail_DesktopNotFound");
            }
            else
            {
                subtitle = Loc.Format("Str_Health_Detail_CommandNotFound", agent.EffectiveExecutable);
            }

            var item = new AgentChoiceItem(
                Id: agent.Id,
                DisplayName: agent.DisplayName,
                IsDesktopApp: agent.IsDesktopApp,
                IsPrefillOnly: agent.IsPrefillOnly,
                Subtitle: subtitle,
                StatusLabel: agent.IsDetected
                    ? Loc.Get("Str_Health_Status_Ready")
                    : Loc.Get("Str_Health_Status_NotDetected"),
                IsDetected: agent.IsDetected,
                IsSelected: isSelected);

            if (agent.IsDesktopApp)
            {
                _desktopAgentChoices.Add(item);
            }
            else
            {
                _cliAgentChoices.Add(item);
            }
        }

        var desktopReady = _desktopAgentChoices.Count(c => c.IsDetected);
        var cliReady = _cliAgentChoices.Count(c => c.IsDetected);
        DesktopAgentsCountText.Text = Loc.Format("Str_Health_Section_ReadyCount", desktopReady, _desktopAgentChoices.Count);
        CliAgentsCountText.Text = Loc.Format("Str_Health_Section_ReadyCount", cliReady, _cliAgentChoices.Count);

        PopulateTerminalPicker(report);
        RenderStep2Data();
        RenderStep3Summary();
    }

    private void PopulateTerminalPicker(EnvironmentHealthReport report)
    {
        var prevChoice = TerminalComboBox.SelectedItem is ComboBoxItem { Tag: TerminalChoiceItem prev } ? prev : null;

        _suppressTerminalSelection = true;
        try
        {
            TerminalComboBox.Items.Clear();
            _terminalChoices.Clear();

            var detectedTerminals = report.Terminals.Where(t => t.IsDetected).ToList();
            var listToShow = detectedTerminals.Count > 0 ? detectedTerminals : report.Terminals.ToList();

            foreach (var terminal in listToShow)
            {
                var choice = new TerminalChoiceItem(terminal.HostMode, terminal.Id, terminal.DisplayName, terminal.IsDetected, terminal.LocatedPath);
                _terminalChoices.Add(choice);
                TerminalComboBox.Items.Add(new ComboBoxItem
                {
                    Content = terminal.DisplayName,
                    Tag = choice,
                });
            }

            var targetId = prevChoice?.Id ?? report.RecommendedTerminal?.Id ?? report.ActiveTerminalId;
            var targetMode = prevChoice?.HostMode ?? report.RecommendedTerminal?.HostMode ?? report.ActiveTerminalHostMode;
            var selectedIndex = _terminalChoices.FindIndex(c =>
                string.Equals(c.HostMode, targetMode, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(c.Id, targetId, StringComparison.OrdinalIgnoreCase));
            TerminalComboBox.SelectedIndex = selectedIndex >= 0 ? selectedIndex : (TerminalComboBox.Items.Count > 0 ? 0 : -1);
        }
        finally
        {
            _suppressTerminalSelection = false;
        }

        UpdateTerminalHintText();
    }

    private void UpdateTerminalHintText()
    {
        var cliSelected = HasSelectedCliAgent();
        TerminalCard.Opacity = cliSelected || _cliAgentChoices.Count == 0 ? 1.0 : 0.76;

        if (!cliSelected && _desktopAgentChoices.Any(c => c.IsSelected))
        {
            TerminalHintText.Text = Loc.Get("Str_Onboarding_Step1_TerminalNotNeeded");
            return;
        }

        if (TerminalComboBox.SelectedItem is ComboBoxItem { Tag: TerminalChoiceItem item })
        {
            TerminalHintText.Text = item.IsDetected
                ? item.LocatedPath ?? Loc.Get("Str_Health_Detail_Available")
                : Loc.Get("Str_Health_Detail_TerminalNotFound");
        }
        else
        {
            TerminalHintText.Text = string.Empty;
        }
    }

    private void RenderStep()
    {
        Step0Panel.Visibility = _stepIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        Step1Panel.Visibility = _stepIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = _stepIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        StepBar0.SetResourceReference(Border.BackgroundProperty, _stepIndex >= 0 ? "PrimaryButtonBg" : "BorderSubtle");
        StepBar1.SetResourceReference(Border.BackgroundProperty, _stepIndex >= 1 ? "PrimaryButtonBg" : "BorderSubtle");
        StepBar2.SetResourceReference(Border.BackgroundProperty, _stepIndex >= 2 ? "PrimaryButtonBg" : "BorderSubtle");

        switch (_stepIndex)
        {
            case 0:
                StepTitleText.Text = Loc.Get("Str_Onboarding_Step1_Title");
                StepSubtitleText.Text = Loc.Get("Str_Onboarding_Step1_Subtitle");
                break;
            case 1:
                StepTitleText.Text = Loc.Get("Str_Onboarding_Step2_Title");
                StepSubtitleText.Text = Loc.Get("Str_Onboarding_Step2_Subtitle");
                RenderStep2Data();
                break;
            default:
                StepTitleText.Text = Loc.Get("Str_Onboarding_Step3_Title");
                StepSubtitleText.Text = Loc.Get("Str_Onboarding_Step3_Subtitle");
                RenderStep3Summary();
                break;
        }

        BackButton.Visibility = _stepIndex > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = _stepIndex < 2 ? Visibility.Visible : Visibility.Collapsed;
        LaterButton.Visibility = _stepIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        TryNowButton.Visibility = _stepIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderStep2Data()
    {
        var snapshot = _getSnapshot();
        var menuTitle = AppSettings.NormalizeContextMenuTitle(snapshot.Settings.ContextMenuTitle)
            ?? AppSettings.DefaultContextMenuTitle;

        var explorer = _report?.Explorer;
        if (explorer is { IsRegistered: true, NeedsRepair: false })
        {
            ExplorerStatusBadge.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            ExplorerStatusBadge.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            ExplorerStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
            ExplorerStatusBadgeText.Text = Loc.Get("Str_Health_Status_Ready");
            ExplorerDescText.Text = Loc.Format("Str_Onboarding_Step2_ExplorerDesc_Ready", menuTitle);
            ExplorerSettingsButton.Visibility = Visibility.Collapsed;
        }
        else if (explorer is { NeedsRepair: true })
        {
            ExplorerStatusBadge.SetResourceReference(Border.BackgroundProperty, "WarningBg");
            ExplorerStatusBadge.SetResourceReference(Border.BorderBrushProperty, "WarningBorder");
            ExplorerStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
            ExplorerStatusBadgeText.Text = Loc.Get("Str_Health_Status_NeedsAttention");
            ExplorerDescText.Text = Loc.Format("Str_Onboarding_Step2_ExplorerDesc_NeedsRepair", menuTitle);
            ExplorerSettingsButton.Visibility = Visibility.Visible;
        }
        else if (explorer is { CanRepair: false })
        {
            ExplorerStatusBadge.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            ExplorerStatusBadge.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            ExplorerStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
            ExplorerStatusBadgeText.Text = Loc.Get("Str_Settings_General_ExplorerIntegration_Badge_MissingFiles");
            ExplorerDescText.Text = Loc.Get("Str_Settings_General_ExplorerIntegration_Desc_MissingFiles");
            ExplorerSettingsButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            ExplorerStatusBadge.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            ExplorerStatusBadge.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            ExplorerStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
            ExplorerStatusBadgeText.Text = Loc.Get("Str_Settings_General_ExplorerIntegration_Badge_NotRegistered");
            ExplorerDescText.Text = Loc.Get("Str_Onboarding_Step2_ExplorerDesc_NotRegistered");
            ExplorerSettingsButton.Visibility = Visibility.Visible;
        }

        var normalizedGesture = GlobalHotkeySpec.NormalizeGesture(snapshot.Settings.GlobalHotkeyGesture);
        HotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(normalizedGesture);
        HotkeyRecorderHint.Text = Loc.Get(_isRecordingHotkey
            ? "Str_Settings_General_Hotkey_RecordingHint"
            : "Str_Settings_General_Hotkey_RecorderHint");
        ResetHotkeyDefaultButton.IsEnabled = !string.Equals(
            normalizedGesture,
            AppSettings.DefaultGlobalHotkeyGesture,
            StringComparison.OrdinalIgnoreCase);
        HotkeyToggle.IsChecked = snapshot.Settings.GlobalHotkeyEnabled;
        RenderHotkeyFeedback(_getHotkeyStatus());

        QuickLaunchDefaultDirPlaceholder.Text = Loc.Format(
            "Str_Onboarding_Step2_DefaultDirPlaceholder",
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!QuickLaunchDefaultDirBox.IsKeyboardFocusWithin && !_hasDefaultDirError)
        {
            SetQuickLaunchDefaultDirBoxText(snapshot.Settings.QuickLaunchDefaultDirectory ?? string.Empty);
        }

        if (_hasDefaultDirError)
        {
            QuickLaunchDefaultDirErrorText.Text = Loc.Get("Str_Settings_General_QuickLaunchDir_NotFound");
        }

        UpdateQuickLaunchDefaultDirControls(snapshot.Settings.QuickLaunchDefaultDirectory);
    }

    private void RenderHotkeyFeedback(HotkeyRegistrationResult status)
    {
        if (!status.IsEnabled)
        {
            HotkeyFeedbackBanner.Visibility = Visibility.Collapsed;
            return;
        }

        HotkeyFeedbackBanner.Visibility = Visibility.Visible;
        var gesture = GlobalHotkeySpec.FormatDisplay(status.Gesture);

        switch (status.Status)
        {
            case HotkeyRegistrationStatusKind.Registered:
                HotkeyFeedbackBanner.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
                HotkeyFeedbackBanner.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
                HotkeyFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
                HotkeyFeedbackText.Text = Loc.Format("Str_Onboarding_Step2_HotkeyFeedback_Ready", gesture);
                break;
            case HotkeyRegistrationStatusKind.Conflict:
                HotkeyFeedbackBanner.SetResourceReference(Border.BackgroundProperty, "WarningBg");
                HotkeyFeedbackBanner.SetResourceReference(Border.BorderBrushProperty, "WarningBorder");
                HotkeyFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "WarningFg");
                HotkeyFeedbackText.Text = Loc.Format("Str_Onboarding_Step2_HotkeyFeedback_Conflict", gesture);
                break;
            default:
                HotkeyFeedbackBanner.SetResourceReference(Border.BackgroundProperty, "DangerBg");
                HotkeyFeedbackBanner.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
                HotkeyFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
                HotkeyFeedbackText.Text = Loc.Format("Str_Onboarding_Step2_HotkeyFeedback_Failed", gesture);
                break;
        }
    }

    private void RenderStep3Summary()
    {
        var separator = Loc.Get("Str_Onboarding_ListSeparator");
        var noneText = Loc.Get("Str_Onboarding_Step3_Summary_NoAgent");

        var desktopNames = _desktopAgentChoices
            .Where(c => c.IsSelected)
            .Select(c => c.DisplayName)
            .ToArray();
        SummaryDesktopAgentsText.Text = desktopNames.Length > 0
            ? string.Join(separator, desktopNames)
            : noneText;

        var cliNames = _cliAgentChoices
            .Where(c => c.IsSelected)
            .Select(c => c.DisplayName)
            .ToArray();
        SummaryCliAgentsText.Text = cliNames.Length > 0
            ? string.Join(separator, cliNames)
            : noneText;

        if (cliNames.Length == 0 && desktopNames.Length > 0)
        {
            SummaryTerminalText.Text = Loc.Get("Str_Onboarding_Step3_Summary_TerminalNotUsed");
        }
        else if (TerminalComboBox.SelectedItem is ComboBoxItem { Tag: TerminalChoiceItem term })
        {
            SummaryTerminalText.Text = term.DisplayName;
        }
        else
        {
            SummaryTerminalText.Text = Loc.Get("Str_Health_Status_NotDetected");
        }

        var hotkeyStatus = _getHotkeyStatus();
        SummaryHotkeyText.Text = hotkeyStatus.Status == HotkeyRegistrationStatusKind.Registered
            ? GlobalHotkeySpec.FormatDisplay(hotkeyStatus.Gesture)
            : hotkeyStatus.Status == HotkeyRegistrationStatusKind.Conflict
                ? Loc.Get("Str_Health_Status_Conflict")
                : Loc.Get("Str_Health_Status_Disabled");

        var configuredDefaultDir = _getSnapshot().Settings.QuickLaunchDefaultDirectory;
        SummaryDefaultDirText.Text = !string.IsNullOrWhiteSpace(configuredDefaultDir)
            ? configuredDefaultDir
            : Loc.Format(
                "Str_Onboarding_Step3_Summary_UserHome",
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    private void PersistStep1Choices()
    {
        var allChoices = AllAgentChoices.ToList();
        if (allChoices.Count == 0)
        {
            return;
        }

        var snapshot = _getSnapshot();
        var updatedPresets = new Dictionary<string, PresetTargetConfig>(
            snapshot.Settings.Presets,
            StringComparer.OrdinalIgnoreCase);

        var selectedIds = allChoices
            .Where(c => c.IsSelected)
            .Select(c => c.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Ensure at least one target stays enabled when no custom targets exist.
        if (selectedIds.Count == 0 && snapshot.CustomTargets.Count == 0)
        {
            var fallbackId = allChoices.FirstOrDefault(c => c.IsDetected)?.Id ?? allChoices[0].Id;
            selectedIds.Add(fallbackId);
            var fallbackItem = allChoices.FirstOrDefault(c => string.Equals(c.Id, fallbackId, StringComparison.OrdinalIgnoreCase));
            if (fallbackItem is not null)
            {
                fallbackItem.IsSelected = true;
            }
        }

        foreach (var preset in snapshot.BuiltInPresets)
        {
            var enabled = selectedIds.Contains(preset.Preset.Id);
            if (updatedPresets.TryGetValue(preset.Preset.Id, out var existing))
            {
                updatedPresets[preset.Preset.Id] = existing with { Enabled = enabled };
            }
            else
            {
                updatedPresets[preset.Preset.Id] = new PresetTargetConfig
                {
                    Enabled = enabled,
                    Order = preset.Order,
                    ExecutableOverride = preset.ExecutableOverride,
                    ExtraArgs = preset.ExtraArgs,
                    Models = preset.Models ?? [],
                    LastModelId = preset.LastModelId,
                    LastLaunchModeId = preset.LastLaunchModeId,
                };
            }
        }

        var firstPreferredAgent = allChoices.FirstOrDefault(c => c.IsSelected && c.IsDetected)?.Id
            ?? allChoices.FirstOrDefault(c => c.IsSelected)?.Id
            ?? snapshot.Settings.LastTargetId;

        var updatedSettings = snapshot.Settings with
        {
            Presets = updatedPresets,
            LastTargetId = firstPreferredAgent,
            LastQuickLaunchTargetId = string.IsNullOrWhiteSpace(snapshot.Settings.LastQuickLaunchTargetId)
                ? firstPreferredAgent
                : snapshot.Settings.LastQuickLaunchTargetId,
        };

        if (TerminalComboBox.SelectedItem is ComboBoxItem { Tag: TerminalChoiceItem selectedTerm })
        {
            updatedSettings = string.Equals(selectedTerm.HostMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase)
                ? updatedSettings with
                {
                    TerminalHostMode = TerminalHostModes.AgentEnvironment,
                    AgentTerminalEnvironment = selectedTerm.Id,
                }
                : updatedSettings with
                {
                    TerminalHostMode = TerminalHostModes.Classic,
                    ClassicTerminalType = selectedTerm.Id,
                };
        }

        _onSaveSettings(updatedSettings);
    }

    private void OnRescanClick(object sender, RoutedEventArgs e) => _ = RunScanAsync(refreshEnvironment: true);

    private void OnAgentChoiceToggleClick(object sender, RoutedEventArgs e)
    {
        _hasUserEditedSelections = true;
        UpdateTerminalHintText();
        RenderStep3Summary();
    }

    private void OnTerminalSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressTerminalSelection)
        {
            return;
        }

        UpdateTerminalHintText();
    }

    private void OnHotkeyToggleClick(object sender, RoutedEventArgs e)
    {
        var enabled = HotkeyToggle.IsChecked == true;
        var snapshot = _getSnapshot();
        var updated = snapshot.Settings with { GlobalHotkeyEnabled = enabled };
        _onSaveSettings(updated);
        RenderHotkeyFeedback(_getHotkeyStatus());
    }

    private void OnHotkeyRecorderGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _isRecordingHotkey = true;
        _onSetHotkeyPaused(true);
        HotkeyRecorderHint.Text = Loc.Get("Str_Settings_General_Hotkey_RecordingHint");
    }

    private void OnHotkeyRecorderLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var wasRecording = _isRecordingHotkey;
        _isRecordingHotkey = false;
        _onSetHotkeyPaused(false);
        HotkeyRecorderHint.Text = Loc.Get("Str_Settings_General_Hotkey_RecorderHint");

        if (wasRecording)
        {
            var snapshot = _getSnapshot();
            HotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(snapshot.Settings.GlobalHotkeyGesture);
            RenderHotkeyFeedback(_getHotkeyStatus());
        }
    }

    private void OnHotkeyRecorderPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var capture = HotkeyRecorderHelper.TryCapture(e);
        e.Handled = true;

        switch (capture.Outcome)
        {
            case HotkeyCaptureOutcome.Cancel:
                Keyboard.ClearFocus();
                Focus();
                return;
            case HotkeyCaptureOutcome.IgnoreModifierOnly:
                return;
            case HotkeyCaptureOutcome.InvalidCombo:
                ShowCustomHotkeyBanner("Warning", Loc.Get("Str_Settings_General_Hotkey_InvalidCombo"));
                return;
            case HotkeyCaptureOutcome.Captured when capture.Spec is not null:
                ApplyNewHotkeyGesture(capture.Spec.CanonicalString);
                Keyboard.ClearFocus();
                Focus();
                return;
        }
    }

    private void OnResetHotkeyDefaultClick(object sender, RoutedEventArgs e)
    {
        ApplyNewHotkeyGesture(AppSettings.DefaultGlobalHotkeyGesture);
    }

    private void ApplyNewHotkeyGesture(string canonicalGesture)
    {
        var normalized = GlobalHotkeySpec.NormalizeGesture(canonicalGesture);
        var snapshot = _getSnapshot();
        var wasPaused = _isRecordingHotkey;
        if (wasPaused)
        {
            _isRecordingHotkey = false;
            _onSetHotkeyPaused(false);
        }

        var updated = snapshot.Settings with { GlobalHotkeyGesture = normalized };
        _onSaveSettings(updated);

        HotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(normalized);
        ResetHotkeyDefaultButton.IsEnabled = !string.Equals(
            normalized,
            AppSettings.DefaultGlobalHotkeyGesture,
            StringComparison.OrdinalIgnoreCase);

        if (updated.GlobalHotkeyEnabled)
        {
            RenderHotkeyFeedback(_getHotkeyStatus());
        }
        else
        {
            ShowCustomHotkeyBanner(
                "Neutral",
                Loc.Format("Str_Onboarding_Step2_HotkeySavedDisabled", GlobalHotkeySpec.FormatDisplay(normalized)));
        }
    }

    private void ShowCustomHotkeyBanner(string tone, string message)
    {
        HotkeyFeedbackBanner.Visibility = Visibility.Visible;
        var (bg, border, fg) = tone switch
        {
            "Warning" => ("WarningBg", "WarningBorder", "WarningFg"),
            "Danger" => ("DangerBg", "DangerBorder", "DangerFg"),
            "Success" => ("SuccessBg", "SuccessBorder", "SuccessFg"),
            _ => ("NeutralBadgeBg", "NeutralBadgeBorder", "TextSecondary"),
        };
        HotkeyFeedbackBanner.SetResourceReference(Border.BackgroundProperty, bg);
        HotkeyFeedbackBanner.SetResourceReference(Border.BorderBrushProperty, border);
        HotkeyFeedbackText.SetResourceReference(TextBlock.ForegroundProperty, fg);
        HotkeyFeedbackText.Text = message;
    }

    private void OnOpenGeneralSettingsClick(object sender, RoutedEventArgs e) =>
        _onOpenSettingsSection(SettingsSections.General);

    private void SetQuickLaunchDefaultDirBoxText(string value)
    {
        _suppressDefaultDirEvents = true;
        try
        {
            QuickLaunchDefaultDirBox.Text = value;
        }
        finally
        {
            _suppressDefaultDirEvents = false;
        }
    }

    private void UpdateQuickLaunchDefaultDirControls(string? savedDirectory)
    {
        QuickLaunchDefaultDirPlaceholder.Visibility = string.IsNullOrEmpty(QuickLaunchDefaultDirBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        ResetQuickLaunchDefaultDirButton.IsEnabled =
            !string.IsNullOrWhiteSpace(QuickLaunchDefaultDirBox.Text) ||
            !string.IsNullOrWhiteSpace(savedDirectory);
        QuickLaunchDefaultDirErrorBanner.Visibility = _hasDefaultDirError
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SaveQuickLaunchDefaultDir(string? normalizedDirectory)
    {
        var snapshot = _getSnapshot();
        if (!string.Equals(snapshot.Settings.QuickLaunchDefaultDirectory, normalizedDirectory, StringComparison.OrdinalIgnoreCase))
        {
            _onSaveSettings(snapshot.Settings with { QuickLaunchDefaultDirectory = normalizedDirectory });
        }

        UpdateQuickLaunchDefaultDirControls(normalizedDirectory);
        RenderStep3Summary();
    }

    private bool TryCommitQuickLaunchDefaultDir(bool focusOnError)
    {
        var normalized = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        if (normalized is not null && !Directory.Exists(normalized))
        {
            _hasDefaultDirError = true;
            QuickLaunchDefaultDirErrorText.Text = Loc.Get("Str_Settings_General_QuickLaunchDir_NotFound");
            UpdateQuickLaunchDefaultDirControls(_getSnapshot().Settings.QuickLaunchDefaultDirectory);
            if (focusOnError)
            {
                QuickLaunchDefaultDirBox.Focus();
                QuickLaunchDefaultDirBox.SelectAll();
            }

            return false;
        }

        _hasDefaultDirError = false;
        SetQuickLaunchDefaultDirBoxText(normalized ?? string.Empty);
        SaveQuickLaunchDefaultDir(normalized);
        return true;
    }

    private void OnQuickLaunchDefaultDirTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressDefaultDirEvents)
        {
            return;
        }

        _hasDefaultDirError = false;
        UpdateQuickLaunchDefaultDirControls(_getSnapshot().Settings.QuickLaunchDefaultDirectory);
    }

    private void OnQuickLaunchDefaultDirLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _ = TryCommitQuickLaunchDefaultDir(focusOnError: false);
    }

    private void OnQuickLaunchDefaultDirPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (TryCommitQuickLaunchDefaultDir(focusOnError: false))
            {
                Keyboard.ClearFocus();
                Focus();
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            var saved = _getSnapshot().Settings.QuickLaunchDefaultDirectory;
            _hasDefaultDirError = false;
            SetQuickLaunchDefaultDirBoxText(saved ?? string.Empty);
            UpdateQuickLaunchDefaultDirControls(saved);
            Keyboard.ClearFocus();
            Focus();
        }
    }

    private void OnBrowseQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        var initialDir = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        if (string.IsNullOrWhiteSpace(initialDir) || !Directory.Exists(initialDir))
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
            var normalized = AppSettings.NormalizeOptionalDirectory(dialog.FolderName);
            _hasDefaultDirError = false;
            SetQuickLaunchDefaultDirBoxText(normalized ?? string.Empty);
            SaveQuickLaunchDefaultDir(normalized);
        }
    }

    private void OnResetQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        _hasDefaultDirError = false;
        SetQuickLaunchDefaultDirBoxText(string.Empty);
        SaveQuickLaunchDefaultDir(null);
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_stepIndex > 0)
        {
            _stepIndex--;
            RenderStep();
        }
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_stepIndex == 0)
        {
            PersistStep1Choices();
        }
        else if (_stepIndex == 1 && !TryCommitQuickLaunchDefaultDir(focusOnError: true))
        {
            return;
        }

        if (_stepIndex < 2)
        {
            _stepIndex++;
            RenderStep();
        }
    }

    private void OnSkipClick(object sender, RoutedEventArgs e)
    {
        OnboardingStateStore.MarkCompleted();
        Close();
    }

    private void OnLaterClick(object sender, RoutedEventArgs e)
    {
        OnboardingStateStore.MarkCompleted();
        Close();
    }

    private void OnTryNowClick(object sender, RoutedEventArgs e)
    {
        PersistStep1Choices();
        var allChoices = AllAgentChoices.ToList();
        var preferredTargetId = allChoices.FirstOrDefault(c => c.IsSelected && c.IsDetected)?.Id
            ?? allChoices.FirstOrDefault(c => c.IsSelected)?.Id;
        OnboardingStateStore.MarkCompleted();
        Close();
        _onTryLauncher(preferredTargetId);
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_isRecordingHotkey || QuickLaunchDefaultDirBox.IsKeyboardFocusWithin)
            {
                return;
            }

            OnboardingStateStore.MarkCompleted();
            Close();
            e.Handled = true;
        }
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

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private sealed class AgentChoiceItem(
        string Id,
        string DisplayName,
        bool IsDesktopApp,
        bool IsPrefillOnly,
        string Subtitle,
        string StatusLabel,
        bool IsDetected,
        bool IsSelected) : INotifyPropertyChanged
    {
        private bool _isSelected = IsSelected;

        public string Id { get; } = Id;
        public string DisplayName { get; } = DisplayName;
        public bool IsDesktopApp { get; } = IsDesktopApp;
        public bool IsPrefillOnly { get; } = IsPrefillOnly;
        public string Subtitle { get; } = Subtitle;
        public string StatusLabel { get; } = StatusLabel;
        public bool IsDetected { get; } = IsDetected;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed record TerminalChoiceItem(
        string HostMode,
        string Id,
        string DisplayName,
        bool IsDetected,
        string? LocatedPath);
}
