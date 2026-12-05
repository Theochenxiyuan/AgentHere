using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class TrayContextMenuWindow : Window
{
    private readonly ThemeManager _themeManager;
    private readonly UiScaleManager _uiScaleManager;
    private readonly Action? _onActivateQuickLaunch;
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenHistory;
    private readonly Action _onExit;
    private readonly Action? _onOpenUpdate;
    private string? _updateVersion;
    private bool _suppressDeactivateHide;

    internal TrayContextMenuWindow(
        ThemeManager themeManager,
        UiScaleManager uiScaleManager,
        Action onOpenSettings,
        Action onOpenHistory,
        Action onExit,
        Action? onActivateQuickLaunch = null,
        Action? onOpenUpdate = null)
    {
        _themeManager = themeManager;
        _uiScaleManager = uiScaleManager;
        _onActivateQuickLaunch = onActivateQuickLaunch;
        _onOpenSettings = onOpenSettings;
        _onOpenHistory = onOpenHistory;
        _onExit = onExit;
        _onOpenUpdate = onOpenUpdate;

        InitializeComponent();
        QuickLaunchButton.Visibility = _onActivateQuickLaunch is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
        ApplyThemeEffects(_themeManager.IsDark);
        OnUiScaleChanged(_uiScaleManager.Scale);
        _themeManager.ThemeChanged += OnThemeChanged;
        _uiScaleManager.ScaleChanged += OnUiScaleChanged;
        Closed += (_, _) =>
        {
            _themeManager.ThemeChanged -= OnThemeChanged;
            _uiScaleManager.ScaleChanged -= OnUiScaleChanged;
        };
    }

    private void OnUiScaleChanged(double scale) =>
        MenuRootGrid.LayoutTransform = UiScaleManager.CreateTransform(scale);

    public void UpdateHotkeyHint(string? displayGesture)
    {
        if (string.IsNullOrWhiteSpace(displayGesture))
        {
            QuickLaunchHotkeyHintText.Text = string.Empty;
            QuickLaunchHotkeyHintText.Visibility = Visibility.Collapsed;
        }
        else
        {
            QuickLaunchHotkeyHintText.Text = displayGesture.Trim();
            QuickLaunchHotkeyHintText.Visibility = Visibility.Visible;
        }
    }

    public bool AllowClose { get; set; }

    /// <param name="version">Offered update version; <c>null</c> hides the entry.</param>
    public void SetUpdateVersion(string? version)
    {
        _updateVersion = string.IsNullOrWhiteSpace(version) || _onOpenUpdate is null ? null : version.Trim();
        RefreshUpdateEntry();
    }

    private void RefreshUpdateEntry()
    {
        UpdateEntryPanel.Visibility = _updateVersion is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateEntryText.Text = _updateVersion is null
            ? string.Empty
            : Localization.Loc.Format("Str_Tray_UpdateTo", _updateVersion);
    }

    public void ShowAtCursor()
    {
        RefreshUpdateEntry();
        _suppressDeactivateHide = true;
        try
        {
            if (!IsVisible)
            {
                Left = -20000;
                Top = -20000;
                Show();
            }

            UpdateLayout();
            WindowPlacementHelper.PlaceContextMenuNearCursor(this);
            WindowPlacementHelper.ForceForeground(this);

            _ = Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() =>
                {
                    WindowPlacementHelper.PlaceContextMenuNearCursor(this);
                    WindowPlacementHelper.ForceForeground(this);
                    _suppressDeactivateHide = false;
                }));
        }
        catch
        {
            _suppressDeactivateHide = false;
            throw;
        }
    }

    public void HideMenu()
    {
        if (IsVisible)
        {
            Hide();
        }
    }

    private void OnThemeChanged(bool isDark) => ApplyThemeEffects(isDark);

    private void ApplyThemeEffects(bool isDark)
    {
        MenuShadowEffect.Opacity = isDark ? 0.46 : 0.16;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_suppressDeactivateHide)
        {
            return;
        }

        HideMenu();
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideMenu();
            e.Handled = true;
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideMenu();
        }
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        HideMenu();
        _onOpenUpdate?.Invoke();
    }

    private void OnQuickLaunchClick(object sender, RoutedEventArgs e)
    {
        HideMenu();
        _onActivateQuickLaunch?.Invoke();
    }

    private void OnHistoryClick(object sender, RoutedEventArgs e)
    {
        HideMenu();
        _onOpenHistory();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        HideMenu();
        _onOpenSettings();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        HideMenu();
        _onExit();
    }
}
