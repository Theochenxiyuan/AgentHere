using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class ActivationPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string? _selectedExplorerDefaultTargetId;
    private string? _selectedQuickLaunchDefaultTargetId;
    private string _selectedContextMenuPlacementMode = LauncherPlacementModes.DefaultContextMenu;
    private string _selectedQuickLaunchPlacementMode = LauncherPlacementModes.DefaultQuickLaunch;
    private bool _suppressFormEvents;

    public ActivationPage()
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
            _selectedExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(snapshot.Settings.ExplorerDefaultTargetId);
            _selectedQuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(snapshot.Settings.QuickLaunchDefaultTargetId);
            _selectedContextMenuPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu);
            _selectedQuickLaunchPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch);

            SettingsUiHelpers.SelectComboBoxByTag(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            SettingsUiHelpers.SelectComboBoxByTag(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);

            CaptureSelectionOnHotkeyToggle.IsChecked = snapshot.Settings.CaptureSelectionOnHotkey;
            AllowClipboardFallbackToggle.IsChecked = snapshot.Settings.AllowClipboardFallbackOnHotkey;
            CaptureFileSelectionOnHotkeyToggle.IsChecked = snapshot.Settings.CaptureFileSelectionOnHotkey;
            HideOnDeactivateToggle.IsChecked = snapshot.Settings.HideOnDeactivate;

            RefreshEntryDefaultAgentComboBoxes();
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateCaptureControls();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        ExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedExplorerDefaultTargetId),
        QuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedQuickLaunchDefaultTargetId),
        CaptureSelectionOnHotkey = CaptureSelectionOnHotkeyToggle.IsChecked == true,
        AllowClipboardFallbackOnHotkey = AllowClipboardFallbackToggle.IsChecked == true,
        CaptureFileSelectionOnHotkey = CaptureFileSelectionOnHotkeyToggle.IsChecked == true,
        ContextMenuPlacementMode = _selectedContextMenuPlacementMode,
        QuickLaunchPlacementMode = _selectedQuickLaunchPlacementMode,
        HideOnDeactivate = HideOnDeactivateToggle.IsChecked == true,
    };

    internal void RefreshLocalizedText()
    {
        RefreshEntryDefaultAgentComboBoxes();

        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            SettingsUiHelpers.RefreshSingleComboBox(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal void RefreshEntryDefaultAgentComboBoxes()
    {
        if (_host is null)
        {
            return;
        }

        var previousSuppress = _suppressFormEvents;
        _suppressFormEvents = true;
        try
        {
            var activeTargets = _host.GetActiveTargetChoices();
            PopulateEntryDefaultAgentComboBox(ExplorerDefaultTargetComboBox, activeTargets, _selectedExplorerDefaultTargetId);
            PopulateEntryDefaultAgentComboBox(QuickLaunchDefaultTargetComboBox, activeTargets, _selectedQuickLaunchDefaultTargetId);
        }
        finally
        {
            _suppressFormEvents = previousSuppress;
        }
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
        SettingsUiHelpers.SelectComboBoxByTag(comboBox, matched ? selectedTargetId! : string.Empty);
    }

    private void OnCaptureSelectionToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        UpdateCaptureControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void UpdateCaptureControls()
    {
        var captureEnabled = CaptureSelectionOnHotkeyToggle.IsChecked == true;
        AllowClipboardFallbackToggle.IsEnabled = captureEnabled;
        ClipboardFallbackRow.Opacity = captureEnabled ? 1.0 : 0.52;
    }

    private void OnEntryDefaultAgentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        if (ReferenceEquals(sender, ExplorerDefaultTargetComboBox))
        {
            var tag = SettingsUiHelpers.GetSelectedComboBoxTag(ExplorerDefaultTargetComboBox);
            var next = AppSettings.NormalizeOptionalId(tag);
            if (string.Equals(next, _selectedExplorerDefaultTargetId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedExplorerDefaultTargetId = next;
            _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
        }
        else if (ReferenceEquals(sender, QuickLaunchDefaultTargetComboBox))
        {
            var tag = SettingsUiHelpers.GetSelectedComboBoxTag(QuickLaunchDefaultTargetComboBox);
            var next = AppSettings.NormalizeOptionalId(tag);
            if (string.Equals(next, _selectedQuickLaunchDefaultTargetId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedQuickLaunchDefaultTargetId = next;
            _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
        }
    }

    private void OnLauncherPlacementSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents ||
            _host is null ||
            sender is not System.Windows.Controls.ComboBox comboBox ||
            SettingsUiHelpers.GetSelectedComboBoxTag(comboBox) is not string mode)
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
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_PlacementChanged", entryTitle, label));
    }

    private void OnGeneralToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }
}
