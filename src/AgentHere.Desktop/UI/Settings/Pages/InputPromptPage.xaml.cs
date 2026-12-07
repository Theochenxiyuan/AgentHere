using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class InputPromptPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string _selectedPastedImageLocation = PastedImageLocations.Workspace;
    private int _selectedClipboardImageAutoAttachSeconds = ClipboardImageAutoAttachWindows.Never;
    private string? _committedDefaultPromptInstructions;
    private bool _suppressFormEvents;

    public InputPromptPage()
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
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateClipboardImageControls();
        UpdateDefaultPromptInstructionsControls();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        PastedImageLocation = _selectedPastedImageLocation,
        CollapseLongPastedText = CollapseLongPastedTextToggle.IsChecked == true,
        ClipboardImageHintEnabled = ClipboardImageHintToggle.IsChecked == true,
        ClipboardImageAutoAttachSeconds = _selectedClipboardImageAutoAttachSeconds,
        ClipboardImageHintWhileOpen = ClipboardImageWhileOpenToggle.IsChecked == true,
        DefaultPromptInstructions = _committedDefaultPromptInstructions,
    };

    internal void RefreshLocalizedText()
    {
        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(ClipboardImageAutoAttachComboBox, ToTag(_selectedClipboardImageAutoAttachSeconds));
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal void TryHandleSaveShortcut()
    {
        if (SaveDefaultPromptInstructionsButton.IsEnabled)
        {
            OnSaveDefaultPromptInstructionsClick(this, new RoutedEventArgs());
        }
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

    private void OnToggleClick(object sender, RoutedEventArgs e)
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
