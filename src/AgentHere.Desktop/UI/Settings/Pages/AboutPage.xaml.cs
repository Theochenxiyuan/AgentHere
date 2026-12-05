using System.Windows;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class AboutPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private bool _suppressFormEvents;

    public AboutPage()
    {
        InitializeComponent();
    }

    internal void Initialize(ISettingsPageHost host, UpdateBindings updates)
    {
        _host = host;
        OpenConfigDirButton.ToolTip = host.ConfigDirectory;
        AboutCard.Initialize(host, updates);
    }

    internal void RevealAboutCard() =>
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => AboutCard.BringIntoView());

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _suppressFormEvents = true;
        try
        {
            AutoCheckUpdatesToggle.IsChecked = snapshot.Settings.AutoCheckUpdates;
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        AutoCheckUpdates = AutoCheckUpdatesToggle.IsChecked == true,
    };

    internal void RefreshLocalizedText() => AboutCard.RefreshLocalizedText();

    internal void OnWindowClosed() => AboutCard.Detach();

    private void OnAboutToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void OnOpenConfigDirectoryClick(object sender, RoutedEventArgs e) => _host?.OpenConfigDirectory();

    private void OnOpenLogDirectoryClick(object sender, RoutedEventArgs e) => _host?.OpenLogDirectory();

    private void OnOpenEnvironmentHealthClick(object sender, RoutedEventArgs e) => _host?.OpenEnvironmentHealth();

    private void OnOpenOnboardingGuideClick(object sender, RoutedEventArgs e) => _host?.OpenOnboardingGuide();

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        try
        {
            var report = _host.BuildDiagnosticsReport();
            System.Windows.Clipboard.SetText(report);
            _host.ShowStatus(Loc.Get("Str_Settings_Status_DiagnosticsCopied"), isError: false);
        }
        catch (Exception exception)
        {
            _host.ShowStatus(Loc.Format("Str_Settings_Status_DiagnosticsCopyFailed", exception.Message), isError: true);
        }
    }

    private void OnReloadFromDiskClick(object sender, RoutedEventArgs e) => _host?.ReloadFromDisk();

    private void OnResetAllSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        _host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ResetConfirmTitle"),
            message: Loc.Get("Str_Settings_General_ResetConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_ResetConfirmAction"),
            onConfirm: _host.RestoreAllDefaultSettings);
    }
}
