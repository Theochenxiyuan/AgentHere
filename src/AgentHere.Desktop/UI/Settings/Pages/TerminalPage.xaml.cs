using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class TerminalPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string _selectedTerminalHostMode = TerminalHostModes.Classic;
    private string _selectedClassicTerminalType = ClassicTerminalTypes.WindowsTerminal;
    private string _selectedAgentTerminalEnvironment = AgentTerminalEnvironments.Herdr;
    private Dictionary<string, string> _committedTerminalPathOverrides = new(StringComparer.OrdinalIgnoreCase);
    private string _selectedHerdrOpenBehavior = HerdrOpenBehaviors.ReuseSpaceTab;
    private string _selectedTerminalWindowBehavior = TerminalWindowBehaviors.NewTab;
    private string _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold;
    private bool _suppressFormEvents;

    public TerminalPage()
    {
        InitializeComponent();
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _suppressFormEvents = true;
        try
        {
            _selectedTerminalHostMode = TerminalHostModes.Normalize(snapshot.Settings.TerminalHostMode);
            _selectedClassicTerminalType = ClassicTerminalTypes.Normalize(snapshot.Settings.ClassicTerminalType);
            _selectedAgentTerminalEnvironment = AgentTerminalEnvironments.Normalize(snapshot.Settings.AgentTerminalEnvironment);
            _committedTerminalPathOverrides = snapshot.Settings.TerminalPathOverrides is not null
                ? new Dictionary<string, string>(snapshot.Settings.TerminalPathOverrides, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _selectedHerdrOpenBehavior = HerdrOpenBehaviors.Normalize(snapshot.Settings.HerdrOpenBehavior);
            _selectedTerminalWindowBehavior = TerminalWindowBehaviors.Normalize(snapshot.Settings.TerminalWindowBehavior);
            _selectedNonInteractiveExitBehavior = NonInteractiveExitBehaviors.Normalize(snapshot.Settings.NonInteractiveExitBehavior);

            HostModeClassicRadio.IsChecked = _selectedTerminalHostMode == TerminalHostModes.Classic;
            HostModeAgentEnvRadio.IsChecked = _selectedTerminalHostMode == TerminalHostModes.AgentEnvironment;
            InlinePrintOutputToggle.IsChecked = snapshot.Settings.InlinePrintOutputEnabled;

            SettingsUiHelpers.SelectComboBoxByTag(ClassicTerminalTypeComboBox, _selectedClassicTerminalType);
            ClassicTerminalExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedClassicTerminalType);

            SettingsUiHelpers.SelectComboBoxByTag(AgentTerminalEnvComboBox, _selectedAgentTerminalEnvironment);
            AgentEnvExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
            SettingsUiHelpers.SelectComboBoxByTag(HerdrOpenBehaviorComboBox, _selectedHerdrOpenBehavior);

            SettingsUiHelpers.SelectComboBoxByTag(WtWindowBehaviorComboBox, _selectedTerminalWindowBehavior);
            SettingsUiHelpers.SelectComboBoxByTag(NonInteractiveExitComboBox, _selectedNonInteractiveExitBehavior);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        TerminalHostMode = _selectedTerminalHostMode,
        ClassicTerminalType = _selectedClassicTerminalType,
        AgentTerminalEnvironment = _selectedAgentTerminalEnvironment,
        TerminalPathOverrides = new Dictionary<string, string>(_committedTerminalPathOverrides, StringComparer.OrdinalIgnoreCase),
        HerdrOpenBehavior = _selectedHerdrOpenBehavior,
        TerminalWindowBehavior = _selectedTerminalWindowBehavior,
        NonInteractiveExitBehavior = _selectedNonInteractiveExitBehavior,
        InlinePrintOutputEnabled = InlinePrintOutputToggle.IsChecked == true,
    };

    internal void RefreshLocalizedText()
    {
        UpdateTerminalProbeBanners();

        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(ClassicTerminalTypeComboBox, _selectedClassicTerminalType);
            SettingsUiHelpers.RefreshSingleComboBox(WtWindowBehaviorComboBox, _selectedTerminalWindowBehavior);
            SettingsUiHelpers.RefreshSingleComboBox(NonInteractiveExitComboBox, _selectedNonInteractiveExitBehavior);
            SettingsUiHelpers.RefreshSingleComboBox(AgentTerminalEnvComboBox, _selectedAgentTerminalEnvironment);
            SettingsUiHelpers.RefreshSingleComboBox(HerdrOpenBehaviorComboBox, _selectedHerdrOpenBehavior);
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal void SelectTerminal(string hostMode, string terminalId, bool persist)
    {
        var normalizedMode = TerminalHostModes.Normalize(hostMode);
        _suppressFormEvents = true;
        try
        {
            _selectedTerminalHostMode = normalizedMode;
            HostModeClassicRadio.IsChecked = normalizedMode == TerminalHostModes.Classic;
            HostModeAgentEnvRadio.IsChecked = normalizedMode == TerminalHostModes.AgentEnvironment;

            if (normalizedMode == TerminalHostModes.AgentEnvironment)
            {
                _selectedAgentTerminalEnvironment = AgentTerminalEnvironments.Normalize(terminalId);
                SettingsUiHelpers.SelectComboBoxByTag(AgentTerminalEnvComboBox, _selectedAgentTerminalEnvironment);
                AgentEnvExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedAgentTerminalEnvironment);
            }
            else
            {
                _selectedClassicTerminalType = ClassicTerminalTypes.Normalize(terminalId);
                SettingsUiHelpers.SelectComboBoxByTag(ClassicTerminalTypeComboBox, _selectedClassicTerminalType);
                ClassicTerminalExeOverrideBox.Text = GetCommittedTerminalOverride(_selectedClassicTerminalType);
            }
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();

        if (persist && _host is not null)
        {
            var label = normalizedMode == TerminalHostModes.AgentEnvironment
                ? GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)
                : GetStandardTerminalDisplayName(_selectedClassicTerminalType);
            _ = _host.PersistSettings(Loc.Format("Str_Health_Status_TerminalSelected", label));
        }
        else if (!persist)
        {
            if (normalizedMode == TerminalHostModes.AgentEnvironment)
            {
                AgentEnvExeOverrideBox.Focus();
            }
            else
            {
                ClassicTerminalExeOverrideBox.Focus();
            }
        }
    }

    private void OnOpenEnvironmentHealthClick(object sender, RoutedEventArgs e) =>
        _host?.OpenEnvironmentHealth();

    internal void TryHandleSaveShortcut()
    {
        if (_selectedTerminalHostMode == TerminalHostModes.Classic && SaveClassicTerminalPathButton.IsEnabled)
        {
            OnSaveClassicTerminalPathClick(this, new RoutedEventArgs());
        }
        else if (_selectedTerminalHostMode == TerminalHostModes.AgentEnvironment && SaveAgentEnvPathButton.IsEnabled)
        {
            OnSaveAgentEnvPathClick(this, new RoutedEventArgs());
        }
    }

    private void OnTerminalHostModeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        _selectedTerminalHostMode = TerminalHostModes.Normalize(mode);
        UpdateTerminalSectionState();
        UpdateTerminalProbeBanners();
        var label = _selectedTerminalHostMode == TerminalHostModes.AgentEnvironment
            ? Loc.Get("Str_Settings_Terminal_HostMode_AgentEnv")
            : Loc.Get("Str_Settings_Terminal_HostMode_Classic");
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_TerminalHostModeChanged", label));
    }

    private void OnInlinePrintOutputToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnClassicTerminalTypeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(ClassicTerminalTypeComboBox) is not string type)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_ClassicTerminalChanged", label));
    }

    private void OnClassicTerminalPathDraftChanged(object sender, TextChangedEventArgs e)
    {
        UpdateTerminalPlaceholdersAndButtons();
    }

    private void OnBrowseClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        var selected = _host?.BrowseForExecutable(ClassicTerminalExeOverrideBox.Text);
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        ClassicTerminalExeOverrideBox.Text = selected;
        UpdateClassicTerminalProbeBanner(useDraft: true);
    }

    private void OnProbeClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var probe = UpdateClassicTerminalProbeBanner(useDraft: true);
        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_TerminalProbeFound"), isError: false);
        }
        else
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_TerminalProbeNotFound"), isError: true);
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
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_TerminalPathDiscarded"), isError: false);
    }

    private void OnSaveClassicTerminalPathClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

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
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_TerminalPathSaved"));
    }

    private void OnAgentTerminalEnvSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(AgentTerminalEnvComboBox) is not string env)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_AgentEnvChanged", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)));
    }

    private void OnAgentEnvPathDraftChanged(object sender, TextChangedEventArgs e)
    {
        UpdateTerminalPlaceholdersAndButtons();
    }

    private void OnBrowseAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        var selected = _host?.BrowseForExecutable(AgentEnvExeOverrideBox.Text);
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        AgentEnvExeOverrideBox.Text = selected;
        UpdateAgentEnvProbeBanner(useDraft: true);
    }

    private void OnProbeAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var probe = UpdateAgentEnvProbeBanner(useDraft: true);
        if (probe.Found && !string.IsNullOrWhiteSpace(probe.LocatedPath))
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_TerminalProbeFound"), isError: false);
        }
        else
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_TerminalProbeNotFound"), isError: true);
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
        _host?.ShowStatus(
            Loc.Format("Str_Settings_Status_AgentEnvPathDiscarded", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)),
            isError: false);
    }

    private void OnSaveAgentEnvPathClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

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
        _ = _host.PersistSettings(
            Loc.Format("Str_Settings_Status_AgentEnvPathSaved", GetAgentEnvDisplayName(_selectedAgentTerminalEnvironment)));
    }

    private void OnHerdrOpenBehaviorSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(HerdrOpenBehaviorComboBox) is not string behavior)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_HerdrOpenChanged", label));
    }

    private void OnTerminalWindowBehaviorSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(WtWindowBehaviorComboBox) is not string behavior)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_WtWindowChanged", label));
    }

    private void OnNonInteractiveExitSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(NonInteractiveExitComboBox) is not string behavior)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_ExitChanged", label));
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
        if (_host is null)
        {
            return;
        }

        _ = UpdateClassicTerminalProbeBanner(useDraft: true);
        _ = UpdateAgentEnvProbeBanner(useDraft: true);
    }

    private TerminalHostProbeResult UpdateClassicTerminalProbeBanner(bool useDraft)
    {
        var overridePath = useDraft
            ? ClassicTerminalExeOverrideBox.Text.Trim()
            : GetCommittedTerminalOverride(_selectedClassicTerminalType);
        var probe = _host!.TerminalHostProber.LocateStandardTerminal(_selectedClassicTerminalType, overridePath);
        SettingsUiHelpers.ApplyProbeBannerStyle(ClassicTerminalProbeBanner, ClassicTerminalProbeText, probe.Found);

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
        var probe = _host!.TerminalHostProber.LocateAgentEnvironment(_selectedAgentTerminalEnvironment, overridePath);
        SettingsUiHelpers.ApplyProbeBannerStyle(AgentEnvProbeBanner, AgentEnvProbeText, probe.Found);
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
}
