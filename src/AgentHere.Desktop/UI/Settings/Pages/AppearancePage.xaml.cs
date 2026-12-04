using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class AppearancePage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string _selectedThemeMode = AppThemeModes.System;
    private string _selectedLauncherWidth = LauncherWidthModes.Standard;
    private int _selectedUiScale = UiScaleLevels.Default;
    private int _selectedLauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Default;
    private bool _suppressFormEvents;

    public AppearancePage()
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
            _selectedThemeMode = AppThemeModes.Normalize(snapshot.Settings.ThemeMode);
            _selectedLauncherWidth = LauncherWidthModes.Normalize(snapshot.Settings.LauncherWidth);
            _selectedUiScale = UiScaleLevels.Normalize(snapshot.Settings.UiScale);
            _selectedLauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Normalize(snapshot.Settings.LauncherBackgroundOpacity);

            ThemeSystemRadio.IsChecked = _selectedThemeMode == AppThemeModes.System;
            ThemeDarkRadio.IsChecked = _selectedThemeMode == AppThemeModes.Dark;
            ThemeLightRadio.IsChecked = _selectedThemeMode == AppThemeModes.Light;

            SettingsUiHelpers.SelectComboBoxByTag(LauncherOpacityComboBox, GetLauncherOpacityComboTag());

            LauncherWidthCompactRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Compact;
            LauncherWidthStandardRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Standard;
            LauncherWidthWideRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.Wide;
            LauncherWidthExtraWideRadio.IsChecked = _selectedLauncherWidth == LauncherWidthModes.ExtraWide;

            UiScale90Radio.IsChecked = _selectedUiScale == 90;
            UiScale100Radio.IsChecked = _selectedUiScale == 100;
            UiScale110Radio.IsChecked = _selectedUiScale == 110;
            UiScale125Radio.IsChecked = _selectedUiScale == 125;
            UiScale150Radio.IsChecked = _selectedUiScale == 150;
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        ThemeMode = _selectedThemeMode,
        LauncherWidth = _selectedLauncherWidth,
        UiScale = _selectedUiScale,
        LauncherBackgroundOpacity = _selectedLauncherBackgroundOpacity,
    };

    internal void RefreshLocalizedText()
    {
        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(LauncherOpacityComboBox, GetLauncherOpacityComboTag());
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    // Hand-edited settings may hold a value between the preset options.
    private string GetLauncherOpacityComboTag() =>
        LauncherBackgroundOpacityLevels.SnapToOption(_selectedLauncherBackgroundOpacity).ToString(CultureInfo.InvariantCulture);

    private void OnThemeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        _selectedThemeMode = AppThemeModes.Normalize(mode);
        _host.ThemeManager.ApplyMode(_selectedThemeMode);
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_ThemeChanged"));
    }

    private void OnLauncherWidthRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || sender is not System.Windows.Controls.RadioButton { Tag: string mode })
        {
            return;
        }

        var normalized = LauncherWidthModes.Normalize(mode);
        if (string.Equals(normalized, _selectedLauncherWidth, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedLauncherWidth = normalized;
        var label = _selectedLauncherWidth switch
        {
            LauncherWidthModes.Compact => Loc.Get("Str_Settings_Launcher_Width_Compact"),
            LauncherWidthModes.Wide => Loc.Get("Str_Settings_Launcher_Width_Wide"),
            LauncherWidthModes.ExtraWide => Loc.Get("Str_Settings_Launcher_Width_ExtraWide"),
            _ => Loc.Get("Str_Settings_Launcher_Width_Standard"),
        };
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_LauncherWidthChanged", label));
    }

    private void OnUiScaleRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents ||
            _host is null ||
            sender is not System.Windows.Controls.RadioButton { Tag: string tag } ||
            !int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            return;
        }

        var normalized = UiScaleLevels.Normalize(percent);
        if (normalized == _selectedUiScale)
        {
            return;
        }

        _selectedUiScale = normalized;
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_UiScaleChanged", normalized));
    }

    private void OnLauncherOpacitySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents ||
            _host is null ||
            SettingsUiHelpers.GetSelectedComboBoxTag(LauncherOpacityComboBox) is not string tag ||
            !int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            return;
        }

        var normalized = LauncherBackgroundOpacityLevels.Normalize(percent);
        if (normalized == _selectedLauncherBackgroundOpacity)
        {
            return;
        }

        _selectedLauncherBackgroundOpacity = normalized;
        var label = normalized >= LauncherBackgroundOpacityLevels.Maximum
            ? Loc.Get("Str_Settings_Appearance_Opacity_Opaque")
            : $"{normalized}%";
        _ = _host.PersistSettings(Loc.Format("Str_Settings_Status_BackgroundOpacityChanged", label));
    }
}
