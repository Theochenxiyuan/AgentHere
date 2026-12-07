using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class ActivationPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string? _selectedExplorerDefaultTargetId;
    private string? _selectedQuickLaunchDefaultTargetId;
    private string _committedGlobalHotkeyGesture = AppSettings.DefaultGlobalHotkeyGesture;
    private string _draftGlobalHotkeyGesture = AppSettings.DefaultGlobalHotkeyGesture;
    private bool _isRecordingGlobalHotkey;
    private string? _committedQuickLaunchDefaultDir;
    private string _selectedContextMenuPlacementMode = LauncherPlacementModes.DefaultContextMenu;
    private string _selectedQuickLaunchPlacementMode = LauncherPlacementModes.DefaultQuickLaunch;
    private string _selectedPastedImageLocation = PastedImageLocations.Workspace;
    private int _selectedClipboardImageAutoAttachSeconds = ClipboardImageAutoAttachWindows.Never;
    private string? _committedDefaultPromptInstructions;
    private bool _suppressFormEvents;

    public ActivationPage()
    {
        InitializeComponent();
    }

    internal bool IsRecordingGlobalHotkey => _isRecordingGlobalHotkey;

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
            _committedGlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(snapshot.Settings.GlobalHotkeyGesture);
            _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
            _committedQuickLaunchDefaultDir = AppSettings.NormalizeOptionalDirectory(snapshot.Settings.QuickLaunchDefaultDirectory);
            _selectedContextMenuPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.ExplorerContextMenu);
            _selectedQuickLaunchPlacementMode = snapshot.Settings.ResolvePlacementMode(LauncherEntryKind.QuickLaunch);

            SettingsUiHelpers.SelectComboBoxByTag(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            SettingsUiHelpers.SelectComboBoxByTag(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);

            GlobalHotkeyEnabledToggle.IsChecked = snapshot.Settings.GlobalHotkeyEnabled;
            GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
            CaptureSelectionOnHotkeyToggle.IsChecked = snapshot.Settings.CaptureSelectionOnHotkey;
            AllowClipboardFallbackToggle.IsChecked = snapshot.Settings.AllowClipboardFallbackOnHotkey;
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;
            HideOnDeactivateToggle.IsChecked = snapshot.Settings.HideOnDeactivate;
            CollapseLongPastedTextToggle.IsChecked = snapshot.Settings.CollapseLongPastedText;
            ClipboardImageHintToggle.IsChecked = snapshot.Settings.ClipboardImageHintEnabled;
            ClipboardImageWhileOpenToggle.IsChecked = snapshot.Settings.ClipboardImageHintWhileOpen;
            _selectedClipboardImageAutoAttachSeconds = ClipboardImageAutoAttachWindows.Normalize(snapshot.Settings.ClipboardImageAutoAttachSeconds);
            SettingsUiHelpers.SelectComboBoxByTag(ClipboardImageAutoAttachComboBox, ToTag(_selectedClipboardImageAutoAttachSeconds));
            _selectedPastedImageLocation = PastedImageLocations.Normalize(snapshot.Settings.PastedImageLocation);
            PastedImageWorkspaceRadio.IsChecked = _selectedPastedImageLocation == PastedImageLocations.Workspace;
            PastedImageTempRadio.IsChecked = _selectedPastedImageLocation == PastedImageLocations.Temp;
            _committedDefaultPromptInstructions = AppSettings.NormalizeDefaultPromptInstructions(snapshot.Settings.DefaultPromptInstructions);
            DefaultPromptInstructionsBox.Text = _committedDefaultPromptInstructions ?? string.Empty;

            RefreshEntryDefaultAgentComboBoxes();
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateGlobalHotkeyControls();
        UpdateQuickLaunchDefaultDirControls();
        UpdateDefaultPromptInstructionsControls();
        UpdateClipboardImageControls();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        ExplorerDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedExplorerDefaultTargetId),
        QuickLaunchDefaultTargetId = AppSettings.NormalizeOptionalId(_selectedQuickLaunchDefaultTargetId),
        GlobalHotkeyEnabled = GlobalHotkeyEnabledToggle.IsChecked == true,
        GlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(_committedGlobalHotkeyGesture),
        QuickLaunchDefaultDirectory = AppSettings.NormalizeOptionalDirectory(_committedQuickLaunchDefaultDir),
        CaptureSelectionOnHotkey = CaptureSelectionOnHotkeyToggle.IsChecked == true,
        AllowClipboardFallbackOnHotkey = AllowClipboardFallbackToggle.IsChecked == true,
        ContextMenuPlacementMode = _selectedContextMenuPlacementMode,
        QuickLaunchPlacementMode = _selectedQuickLaunchPlacementMode,
        HideOnDeactivate = HideOnDeactivateToggle.IsChecked == true,
        PastedImageLocation = _selectedPastedImageLocation,
        CollapseLongPastedText = CollapseLongPastedTextToggle.IsChecked == true,
        ClipboardImageHintEnabled = ClipboardImageHintToggle.IsChecked == true,
        ClipboardImageAutoAttachSeconds = _selectedClipboardImageAutoAttachSeconds,
        ClipboardImageHintWhileOpen = ClipboardImageWhileOpenToggle.IsChecked == true,
        DefaultPromptInstructions = _committedDefaultPromptInstructions,
    };

    internal void RefreshLocalizedText()
    {
        RefreshEntryDefaultAgentComboBoxes();

        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(ContextMenuPlacementComboBox, _selectedContextMenuPlacementMode);
            SettingsUiHelpers.RefreshSingleComboBox(QuickLaunchPlacementComboBox, _selectedQuickLaunchPlacementMode);
            SettingsUiHelpers.RefreshSingleComboBox(ClipboardImageAutoAttachComboBox, ToTag(_selectedClipboardImageAutoAttachSeconds));
        }
        finally
        {
            _suppressFormEvents = false;
        }

        RefreshGlobalHotkeyStatusBadge();
    }

    internal void TryHandleSaveShortcut()
    {
        if (SaveGlobalHotkeyButton.IsEnabled)
        {
            OnSaveGlobalHotkeyClick(this, new RoutedEventArgs());
        }

        if (SaveQuickLaunchDefaultDirButton.IsEnabled)
        {
            OnSaveQuickLaunchDefaultDirClick(this, new RoutedEventArgs());
        }

        if (SaveDefaultPromptInstructionsButton.IsEnabled)
        {
            OnSaveDefaultPromptInstructionsClick(this, new RoutedEventArgs());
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

    private void OnGlobalHotkeyToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        if (!_host.PersistSettings(Loc.Get("Str_Settings_Status_Saved")))
        {
            RefreshGlobalHotkeyStatusBadge();
            return;
        }

        ApplyHotkeyRegistrationToast(isToggleOff: GlobalHotkeyEnabledToggle.IsChecked != true);
    }

    private void OnHotkeyRecorderGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _isRecordingGlobalHotkey = true;
        _host?.SetHotkeyPaused(true);
        GlobalHotkeyRecorderPlaceholder.Text = Loc.Get("Str_Settings_General_Hotkey_RecordingHint");
    }

    private void OnHotkeyRecorderLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _isRecordingGlobalHotkey = false;
        _host?.SetHotkeyPaused(false);
        GlobalHotkeyRecorderPlaceholder.Text = Loc.Get("Str_Settings_General_Hotkey_RecorderHint");
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_draftGlobalHotkeyGesture);
    }

    private void OnHotkeyRecorderPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var capture = HotkeyRecorderHelper.TryCapture(e);
        e.Handled = true;

        switch (capture.Outcome)
        {
            case HotkeyCaptureOutcome.Cancel:
                Keyboard.ClearFocus();
                _host?.FocusWindow();
                return;
            case HotkeyCaptureOutcome.IgnoreModifierOnly:
                return;
            case HotkeyCaptureOutcome.InvalidCombo:
                _host?.ShowStatus(Loc.Get("Str_Settings_General_Hotkey_InvalidCombo"), isError: true);
                return;
            case HotkeyCaptureOutcome.Captured when capture.Spec is not null:
                _draftGlobalHotkeyGesture = capture.Spec.CanonicalString;
                GlobalHotkeyRecorderBox.Text = capture.Spec.DisplayString;
                UpdateGlobalHotkeyControls();
                return;
        }
    }

    private void OnDiscardGlobalHotkeyClick(object sender, RoutedEventArgs e)
    {
        _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
        UpdateGlobalHotkeyControls();
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_HotkeyDiscarded"), isError: false);
    }

    private void OnSaveGlobalHotkeyClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _committedGlobalHotkeyGesture = GlobalHotkeySpec.NormalizeGesture(_draftGlobalHotkeyGesture);
        _draftGlobalHotkeyGesture = _committedGlobalHotkeyGesture;
        GlobalHotkeyRecorderBox.Text = GlobalHotkeySpec.FormatDisplay(_committedGlobalHotkeyGesture);
        UpdateGlobalHotkeyControls();

        if (!_host.PersistSettings(Loc.Get("Str_Settings_Status_HotkeySaved")))
        {
            RefreshGlobalHotkeyStatusBadge();
            return;
        }

        ApplyHotkeyRegistrationToast(isToggleOff: GlobalHotkeyEnabledToggle.IsChecked != true);
    }

    private void ApplyHotkeyRegistrationToast(bool isToggleOff)
    {
        if (_host is null)
        {
            return;
        }

        RefreshGlobalHotkeyStatusBadge();
        var status = _host.GetHotkeyStatus();
        if (isToggleOff)
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_HotkeyDisabled"), isError: false);
            return;
        }

        var display = GlobalHotkeySpec.FormatDisplay(status.Gesture ?? _committedGlobalHotkeyGesture);
        switch (status.Status)
        {
            case HotkeyRegistrationStatusKind.Registered:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_HotkeyRegistered", display), isError: false);
                break;
            case HotkeyRegistrationStatusKind.Conflict:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_HotkeyConflict", display), isError: true);
                break;
            case HotkeyRegistrationStatusKind.InvalidGesture:
                _host.ShowStatus(Loc.Get("Str_Settings_General_Hotkey_InvalidCombo"), isError: true);
                break;
            case HotkeyRegistrationStatusKind.Failed:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_HotkeyFailed", display), isError: true);
                break;
        }
    }

    private void RefreshGlobalHotkeyStatusBadge()
    {
        if (_host is null)
        {
            return;
        }

        var enabled = GlobalHotkeyEnabledToggle.IsChecked == true;
        if (!enabled)
        {
            GlobalHotkeyStatusBadge.Visibility = Visibility.Collapsed;
            return;
        }

        var status = _host.GetHotkeyStatus();
        GlobalHotkeyStatusBadge.Visibility = Visibility.Visible;
        if (status.Status == HotkeyRegistrationStatusKind.Registered)
        {
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            GlobalHotkeyStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
            GlobalHotkeyStatusBadgeText.Text = Loc.Get("Str_Settings_General_Hotkey_BadgeActive");
        }
        else
        {
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BackgroundProperty, "DangerBg");
            GlobalHotkeyStatusBadge.SetResourceReference(Border.BorderBrushProperty, "DangerBorder");
            GlobalHotkeyStatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
            GlobalHotkeyStatusBadgeText.Text = status.Status == HotkeyRegistrationStatusKind.Conflict
                ? Loc.Get("Str_Settings_General_Hotkey_BadgeConflict")
                : Loc.Get("Str_Settings_General_Hotkey_BadgeFailed");
        }
    }

    private void OnCaptureSelectionToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        UpdateGlobalHotkeyControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void UpdateGlobalHotkeyControls()
    {
        var isDirty = !string.Equals(
            GlobalHotkeySpec.NormalizeGesture(_draftGlobalHotkeyGesture),
            _committedGlobalHotkeyGesture,
            StringComparison.OrdinalIgnoreCase);
        DiscardGlobalHotkeyButton.IsEnabled = isDirty;
        SaveGlobalHotkeyButton.IsEnabled = isDirty;

        var captureEnabled = CaptureSelectionOnHotkeyToggle.IsChecked == true;
        AllowClipboardFallbackToggle.IsEnabled = captureEnabled;
        ClipboardFallbackRow.Opacity = captureEnabled ? 1.0 : 0.52;

        RefreshGlobalHotkeyStatusBadge();
    }

    private void OnQuickLaunchDefaultDirDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateQuickLaunchDefaultDirControls();
    }

    private void OnBrowseQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var initialDir = QuickLaunchDefaultDirBox.Text.Trim();
        if (!System.IO.Directory.Exists(initialDir))
        {
            initialDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        var selected = _host.BrowseForFolder(
            Loc.Get("Str_Settings_General_QuickLaunchDir_BrowseTitle"),
            initialDir);
        if (!string.IsNullOrWhiteSpace(selected))
        {
            QuickLaunchDefaultDirBox.Text = selected;
            UpdateQuickLaunchDefaultDirControls();
        }
    }

    private void OnDiscardQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateQuickLaunchDefaultDirControls();
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_QuickLaunchDirDiscarded"), isError: false);
    }

    private void OnSaveQuickLaunchDefaultDirClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var normalized = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        if (normalized is not null && !System.IO.Directory.Exists(normalized))
        {
            _host.ShowStatus(Loc.Get("Str_Settings_General_QuickLaunchDir_NotFound"), isError: true);
            return;
        }

        _committedQuickLaunchDefaultDir = normalized;
        _suppressFormEvents = true;
        try
        {
            QuickLaunchDefaultDirBox.Text = _committedQuickLaunchDefaultDir ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateQuickLaunchDefaultDirControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_QuickLaunchDirSaved"));
    }

    private void UpdateQuickLaunchDefaultDirControls()
    {
        var draftNormalized = AppSettings.NormalizeOptionalDirectory(QuickLaunchDefaultDirBox.Text);
        QuickLaunchDefaultDirPlaceholder.Visibility = string.IsNullOrEmpty(QuickLaunchDefaultDirBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var isDirty = !string.Equals(draftNormalized, _committedQuickLaunchDefaultDir, StringComparison.OrdinalIgnoreCase);
        DiscardQuickLaunchDefaultDirButton.IsEnabled = isDirty;
        SaveQuickLaunchDefaultDirButton.IsEnabled = isDirty;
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

    private void OnPastedImageLocationRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || sender is not System.Windows.Controls.RadioButton { Tag: string location })
        {
            return;
        }

        var normalized = PastedImageLocations.Normalize(location);
        if (string.Equals(normalized, _selectedPastedImageLocation, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedPastedImageLocation = normalized;
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnClipboardImageHintToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        UpdateClipboardImageControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnClipboardImageAutoAttachSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents ||
            _host is null ||
            !int.TryParse(SettingsUiHelpers.GetSelectedComboBoxTag(ClipboardImageAutoAttachComboBox), out var seconds))
        {
            return;
        }

        var normalized = ClipboardImageAutoAttachWindows.Normalize(seconds);
        if (normalized == _selectedClipboardImageAutoAttachSeconds)
        {
            return;
        }

        _selectedClipboardImageAutoAttachSeconds = normalized;
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void UpdateClipboardImageControls()
    {
        var hintEnabled = ClipboardImageHintToggle.IsChecked == true;
        ClipboardImageAutoAttachComboBox.IsEnabled = hintEnabled;
        ClipboardImageWhileOpenToggle.IsEnabled = hintEnabled;
        ClipboardImageAutoAttachRow.Opacity = hintEnabled ? 1.0 : 0.52;
        ClipboardImageWhileOpenRow.Opacity = hintEnabled ? 1.0 : 0.52;
    }

    private static string ToTag(int seconds) => seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void OnGeneralToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnDefaultPromptInstructionsDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateDefaultPromptInstructionsControls();
    }

    private void OnDiscardDefaultPromptInstructionsClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            DefaultPromptInstructionsBox.Text = _committedDefaultPromptInstructions ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateDefaultPromptInstructionsControls();
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_DefaultPromptDiscarded"), isError: false);
    }

    private void OnSaveDefaultPromptInstructionsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _committedDefaultPromptInstructions = AppSettings.NormalizeDefaultPromptInstructions(DefaultPromptInstructionsBox.Text);
        _suppressFormEvents = true;
        try
        {
            DefaultPromptInstructionsBox.Text = _committedDefaultPromptInstructions ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateDefaultPromptInstructionsControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_DefaultPromptSaved"));
    }

    private void UpdateDefaultPromptInstructionsControls()
    {
        DefaultPromptInstructionsPlaceholder.Visibility = string.IsNullOrEmpty(DefaultPromptInstructionsBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var draftNormalized = AppSettings.NormalizeDefaultPromptInstructions(DefaultPromptInstructionsBox.Text);
        var isDirty = !string.Equals(draftNormalized, _committedDefaultPromptInstructions, StringComparison.Ordinal);
        DiscardDefaultPromptInstructionsButton.IsEnabled = isDirty;
        SaveDefaultPromptInstructionsButton.IsEnabled = isDirty;
    }
}
