using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class EnvironmentHealthOverlay : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<HealthRowItem> _desktopAgentRows = [];
    private readonly ObservableCollection<HealthRowItem> _cliAgentRows = [];
    private readonly ObservableCollection<HealthRowItem> _terminalRows = [];
    private readonly ObservableCollection<HealthRowItem> _integrationRows = [];

    private EnvironmentHealthService? _healthService;
    private Func<LauncherConfigSnapshot>? _getSnapshot;
    private Func<IEnumerable<string>, int>? _onEnableBuiltInAgents;
    private Action<string>? _onNavigateToAgent;
    private Action<string, string, bool>? _onSelectTerminal;
    private Action<int>? _onNavigateToSection;
    private Action? _onCopyDiagnostics;
    private Action<string, bool>? _onShowStatus;

    private CancellationTokenSource? _scanCts;
    private EnvironmentHealthReport? _lastReport;
    private bool _isScanning;

    public EnvironmentHealthOverlay()
    {
        InitializeComponent();
        DesktopAgentsItems.ItemsSource = _desktopAgentRows;
        CliAgentsItems.ItemsSource = _cliAgentRows;
        TerminalsItems.ItemsSource = _terminalRows;
        IntegrationsItems.ItemsSource = _integrationRows;
    }

    internal bool IsOpen => Visibility == Visibility.Visible;

    internal void Initialize(
        EnvironmentHealthService healthService,
        Func<LauncherConfigSnapshot> getSnapshot,
        Func<IEnumerable<string>, int> onEnableBuiltInAgents,
        Action<string> onNavigateToAgent,
        Action<string, string, bool> onSelectTerminal,
        Action<int> onNavigateToSection,
        Action onCopyDiagnostics,
        Action<string, bool> onShowStatus)
    {
        _healthService = healthService;
        _getSnapshot = getSnapshot;
        _onEnableBuiltInAgents = onEnableBuiltInAgents;
        _onNavigateToAgent = onNavigateToAgent;
        _onSelectTerminal = onSelectTerminal;
        _onNavigateToSection = onNavigateToSection;
        _onCopyDiagnostics = onCopyDiagnostics;
        _onShowStatus = onShowStatus;
    }

    internal void Open()
    {
        Visibility = Visibility.Visible;
        HealthScrollViewer.ScrollToTop();
        _ = RunScanAsync(refreshEnvironment: true);
    }

    internal void Close()
    {
        CancelScan();
        Visibility = Visibility.Collapsed;
    }

    internal void CancelScan()
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = null;
        _isScanning = false;
    }

    internal void UpdateShadow(bool isDark)
    {
        HealthModalShadow.Opacity = isDark ? 0.55 : 0.22;
    }

    internal void RefreshLocalizedText()
    {
        if (_isScanning)
        {
            SummaryText.Text = Loc.Get("Str_Health_Scanning");
            return;
        }

        if (_lastReport is not null)
        {
            RenderReport(_lastReport);
        }
    }

    private async Task RunScanAsync(bool refreshEnvironment)
    {
        if (_healthService is null || _getSnapshot is null)
        {
            return;
        }

        CancelScan();
        var cts = new CancellationTokenSource();
        _scanCts = cts;
        _isScanning = true;

        RescanButton.IsEnabled = false;
        SummaryText.Text = Loc.Get("Str_Health_Scanning");
        NewlyDiscoveredBanner.Visibility = Visibility.Collapsed;

        if (_lastReport is null)
        {
            ScanningText.Visibility = Visibility.Visible;
            SectionsPanel.Visibility = Visibility.Collapsed;
        }

        try
        {
            var snapshot = _getSnapshot();
            var report = await _healthService.ScanAsync(snapshot, refreshEnvironment, cts.Token);
            if (cts.IsCancellationRequested || !IsOpen)
            {
                return;
            }

            _lastReport = report;
            RenderReport(report);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            if (!cts.IsCancellationRequested)
            {
                SummaryText.Text = Loc.Format("Str_Health_ScanFailed", exception.Message);
                _onShowStatus?.Invoke(Loc.Format("Str_Health_ScanFailed", exception.Message), true);
            }
        }
        finally
        {
            if (ReferenceEquals(_scanCts, cts))
            {
                _isScanning = false;
                RescanButton.IsEnabled = true;
                ScanningText.Visibility = Visibility.Collapsed;
                SectionsPanel.Visibility = Visibility.Visible;
            }
        }
    }

    private void RenderReport(EnvironmentHealthReport report)
    {
        var terminalSummary = report.ActiveTerminal is { IsDetected: true } activeTerm
            ? Loc.Format("Str_Health_Summary_TerminalReady", activeTerm.DisplayName)
            : Loc.Get("Str_Health_Summary_TerminalMissing");

        SummaryText.Text = report.HasAnyDetectedAgent
            ? Loc.Format(
                "Str_Health_Summary_Detected",
                report.DetectedDesktopAgentsCount,
                report.DetectedCliAgentsCount,
                terminalSummary)
            : Loc.Format("Str_Health_Summary_None", terminalSummary);

        var discovered = report.NewlyDiscoveredAgents;
        if (discovered.Count > 0)
        {
            NewlyDiscoveredText.Text = Loc.Format("Str_Health_NewlyDiscovered_Text", discovered.Count);
            EnableAllDiscoveredButton.Content = Loc.Format("Str_Health_NewlyDiscovered_Btn", discovered.Count);
            NewlyDiscoveredBanner.Visibility = Visibility.Visible;
        }
        else
        {
            NewlyDiscoveredBanner.Visibility = Visibility.Collapsed;
        }

        _desktopAgentRows.Clear();
        _cliAgentRows.Clear();
        foreach (var agent in report.Agents)
        {
            var category = agent.IsCustom
                ? Loc.Get("Str_Health_Tag_Custom")
                : agent.IsPrefillOnly
                    ? Loc.Get("Str_Settings_Agents_Badge_PrefillOnly")
                    : null;

            var (statusText, tone) = agent.State switch
            {
                EnvironmentItemState.ReadyEnabled => (Loc.Get("Str_Health_Status_ReadyEnabled"), "Success"),
                EnvironmentItemState.ReadyDisabled => (Loc.Get("Str_Health_Status_ReadyDisabled"), "Info"),
                _ => (Loc.Get("Str_Health_Status_NotDetected"), "Neutral"),
            };

            string detail;
            if (agent.IsDetected)
            {
                detail = !string.IsNullOrWhiteSpace(agent.LocatedPath)
                    ? agent.LocatedPath!
                    : !string.IsNullOrWhiteSpace(agent.ProtocolScheme)
                        ? Loc.Format("Str_Health_Detail_ProtocolRegistered", agent.ProtocolScheme)
                        : Loc.Get("Str_Health_Detail_Available");
            }
            else if (agent.IsDesktopApp)
            {
                detail = Loc.Get("Str_Health_Detail_DesktopNotFound");
            }
            else
            {
                detail = Loc.Format("Str_Health_Detail_CommandNotFound", agent.EffectiveExecutable);
            }

            string? actionLabel = null;
            Action? action = null;
            if (!agent.IsCustom && agent.IsDetected && !agent.Enabled)
            {
                actionLabel = Loc.Get("Str_Health_Action_Enable");
                var targetId = agent.Id;
                action = () => EnableAgentsAndRefresh([targetId]);
            }
            else if (!agent.IsCustom && !agent.IsDetected)
            {
                actionLabel = Loc.Get("Str_Health_Action_Configure");
                var targetId = agent.Id;
                action = () =>
                {
                    Close();
                    _onNavigateToAgent?.Invoke(targetId);
                };
            }

            var row = new HealthRowItem(
                Title: agent.DisplayName,
                CategoryTag: category,
                StatusText: statusText,
                BadgeTone: tone,
                Detail: detail,
                DetailToolTip: agent.LocatedPath ?? detail,
                ActionLabel: actionLabel,
                Action: action);

            if (agent.IsDesktopApp)
            {
                _desktopAgentRows.Add(row);
            }
            else
            {
                _cliAgentRows.Add(row);
            }
        }

        DesktopAgentsCountText.Text = Loc.Format(
            "Str_Health_Section_ReadyCount",
            report.DetectedDesktopAgentsCount,
            report.DesktopAgentsCount);
        CliAgentsCountText.Text = Loc.Format(
            "Str_Health_Section_ReadyCount",
            report.DetectedCliAgentsCount,
            report.CliAgentsCount);

        _terminalRows.Clear();
        foreach (var terminal in report.Terminals)
        {
            var category = string.Equals(terminal.HostMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase)
                ? Loc.Get("Str_Health_Tag_AgentTerminal")
                : Loc.Get("Str_Health_Tag_ClassicTerminal");

            var (statusText, tone) = terminal.IsSelected
                ? terminal.IsDetected
                    ? (Loc.Get("Str_Health_Status_CurrentReady"), "Success")
                    : (Loc.Get("Str_Health_Status_CurrentMissing"), "Warning")
                : terminal.IsDetected
                    ? (Loc.Get("Str_Health_Status_Ready"), "Info")
                    : (Loc.Get("Str_Health_Status_NotDetected"), "Neutral");

            var detail = terminal.IsDetected
                ? terminal.LocatedPath ?? Loc.Get("Str_Health_Detail_Available")
                : Loc.Get("Str_Health_Detail_TerminalNotFound");

            string? actionLabel = null;
            Action? action = null;
            if (terminal.IsDetected && !terminal.IsSelected)
            {
                actionLabel = Loc.Get("Str_Health_Action_UseDefault");
                var hostMode = terminal.HostMode;
                var terminalId = terminal.Id;
                action = () =>
                {
                    _onSelectTerminal?.Invoke(hostMode, terminalId, true);
                    _ = RunScanAsync(refreshEnvironment: false);
                };
            }
            else if (!terminal.IsDetected && terminal.IsSelected)
            {
                actionLabel = Loc.Get("Str_Health_Action_Configure");
                var hostMode = terminal.HostMode;
                var terminalId = terminal.Id;
                action = () =>
                {
                    Close();
                    _onSelectTerminal?.Invoke(hostMode, terminalId, false);
                };
            }

            _terminalRows.Add(new HealthRowItem(
                Title: terminal.DisplayName,
                CategoryTag: category,
                StatusText: statusText,
                BadgeTone: tone,
                Detail: detail,
                DetailToolTip: terminal.LocatedPath ?? detail,
                ActionLabel: actionLabel,
                Action: action));
        }

        _integrationRows.Clear();

        // 1. File Explorer context menu
        var explorerReady = report.Explorer.IsRegistered && !report.Explorer.NeedsRepair;
        var explorerModeText = report.Explorer.ActiveModeName == "classic"
            ? Loc.Get("Str_Settings_General_ExplorerIntegration_Mode_Classic")
            : Loc.Get("Str_Settings_General_ExplorerIntegration_Mode_Modern");
        var (explorerStatusText, explorerTone, explorerDetail, showExplorerSettingsAction) = report.Explorer.State switch
        {
            EnvironmentItemState.ReadyEnabled => (
                Loc.Get("Str_Health_Status_Ready"),
                "Success",
                report.Explorer.RegisteredPath ?? Loc.Get("Str_Health_Detail_ExplorerReady"),
                false),
            EnvironmentItemState.Warning => (
                Loc.Get("Str_Health_Status_NeedsAttention"),
                "Warning",
                Loc.Get("Str_Health_Detail_ExplorerNeedsRepair"),
                true),
            EnvironmentItemState.ReadyDisabled => (
                Loc.Get("Str_Settings_General_ExplorerIntegration_Badge_NotRegistered"),
                "Neutral",
                Loc.Get("Str_Health_Detail_ExplorerNotRegistered"),
                true),
            _ => (
                Loc.Get("Str_Settings_General_ExplorerIntegration_Badge_MissingFiles"),
                "Neutral",
                Loc.Get("Str_Settings_General_ExplorerIntegration_Desc_MissingFiles"),
                false),
        };
        _integrationRows.Add(new HealthRowItem(
            Title: Loc.Get("Str_Health_Item_Explorer"),
            CategoryTag: explorerReady ? explorerModeText : null,
            StatusText: explorerStatusText,
            BadgeTone: explorerTone,
            Detail: explorerDetail,
            DetailToolTip: report.Explorer.RegisteredPath ?? explorerDetail,
            ActionLabel: showExplorerSettingsAction ? Loc.Get("Str_Health_Action_OpenSettings") : null,
            Action: showExplorerSettingsAction
                ? () =>
                {
                    Close();
                    _onNavigateToSection?.Invoke(Core.Activation.SettingsSections.General);
                }
                : null));

        // 2. Global hotkey
        var (hotkeyStatusText, hotkeyTone, hotkeyDetail) = report.Hotkey.Kind switch
        {
            HotkeyHealthKind.Registered => (
                Loc.Get("Str_Health_Status_Enabled"),
                "Success",
                Loc.Format("Str_Health_Detail_HotkeyActive", report.Hotkey.Gesture)),
            HotkeyHealthKind.Conflict => (
                Loc.Get("Str_Health_Status_Conflict"),
                "Warning",
                Loc.Format("Str_Health_Detail_HotkeyConflict", report.Hotkey.Gesture)),
            HotkeyHealthKind.Disabled => (
                Loc.Get("Str_Health_Status_Disabled"),
                "Neutral",
                Loc.Format("Str_Health_Detail_HotkeyDisabled", report.Hotkey.Gesture)),
            _ => (
                Loc.Get("Str_Health_Status_NeedsAttention"),
                "Danger",
                Loc.Format("Str_Health_Detail_HotkeyFailed", report.Hotkey.Gesture)),
        };

        _integrationRows.Add(new HealthRowItem(
            Title: Loc.Get("Str_Health_Item_Hotkey"),
            CategoryTag: null,
            StatusText: hotkeyStatusText,
            BadgeTone: hotkeyTone,
            Detail: hotkeyDetail,
            DetailToolTip: hotkeyDetail,
            ActionLabel: Loc.Get("Str_Health_Action_OpenSettings"),
            Action: () =>
            {
                Close();
                _onNavigateToSection?.Invoke(Core.Activation.SettingsSections.Activation);
            }));

        // 3. agenthere CLI alias
        var aliasReady = report.CliAlias.IsReady;
        _integrationRows.Add(new HealthRowItem(
            Title: Loc.Get("Str_Health_Item_CliAlias"),
            CategoryTag: null,
            StatusText: aliasReady
                ? Loc.Get("Str_Health_Status_Ready")
                : Loc.Get("Str_Health_Status_NotDetected"),
            BadgeTone: aliasReady ? "Success" : "Neutral",
            Detail: aliasReady
                ? report.CliAlias.LocatedPath ?? Loc.Get("Str_Health_Detail_CliAliasReady")
                : Loc.Get("Str_Health_Detail_CliAliasUnavailable"),
            DetailToolTip: report.CliAlias.LocatedPath,
            ActionLabel: aliasReady ? null : Loc.Get("Str_Health_Action_OpenSettings"),
            Action: aliasReady
                ? null
                : () =>
                {
                    Close();
                    _onNavigateToSection?.Invoke(Core.Activation.SettingsSections.General);
                }));
    }

    private void EnableAgentsAndRefresh(IEnumerable<string> ids)
    {
        if (_onEnableBuiltInAgents is null)
        {
            return;
        }

        var enabledCount = _onEnableBuiltInAgents(ids);
        if (enabledCount > 0)
        {
            _ = RunScanAsync(refreshEnvironment: false);
        }
    }

    private void OnBackdropMouseDown(object sender, MouseButtonEventArgs e) => Close();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnRescanClick(object sender, RoutedEventArgs e) => _ = RunScanAsync(refreshEnvironment: true);

    private void OnEnableAllDiscoveredClick(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null)
        {
            return;
        }

        var ids = _lastReport.NewlyDiscoveredAgents.Select(a => a.Id).ToArray();
        if (ids.Length > 0)
        {
            EnableAgentsAndRefresh(ids);
        }
    }

    private void OnRowActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: HealthRowItem item })
        {
            item.Action?.Invoke();
        }
    }

    private void OnCopyReportClick(object sender, RoutedEventArgs e) => _onCopyDiagnostics?.Invoke();

    private sealed record HealthRowItem(
        string Title,
        string? CategoryTag,
        string StatusText,
        string BadgeTone,
        string Detail,
        string? DetailToolTip,
        string? ActionLabel,
        Action? Action)
    {
        public bool HasCategoryTag => !string.IsNullOrWhiteSpace(CategoryTag);
        public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);
        public bool HasAction => !string.IsNullOrWhiteSpace(ActionLabel) && Action is not null;
    }
}
