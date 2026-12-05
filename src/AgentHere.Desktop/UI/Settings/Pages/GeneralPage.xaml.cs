using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class GeneralPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string _selectedLanguageMode = AppLanguageModes.System;
    private string? _committedContextMenuTitle;
    private bool _suppressFormEvents;
    private bool _isCheckingUpdates;
    private bool _isRepairingExplorerIntegration;
    private string? _latestReleaseUrl;
    private string? _latestReleaseVersion;
    private ExplorerIntegrationMode _selectedExplorerMode = ExplorerIntegrationMode.SparsePackage;
    private ExplorerIntegrationStatus? _explorerIntegrationStatus;
    private CancellationTokenSource? _updateCheckCts;

    public GeneralPage()
    {
        InitializeComponent();
        var displayVersion = $"v{AppVersionHelper.GetDisplayVersion()}";
        AboutVersionTitleText.Text = $"AgentHere {displayVersion}";
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
        OpenConfigDirButton.ToolTip = host.ConfigDirectory;
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        _suppressFormEvents = true;
        try
        {
            _selectedLanguageMode = AppLanguageModes.Normalize(snapshot.Settings.Language);
            _committedContextMenuTitle = AppSettings.NormalizeContextMenuTitle(snapshot.Settings.ContextMenuTitle);

            SettingsUiHelpers.SelectComboBoxByTag(LanguageComboBox, _selectedLanguageMode);
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
            ShowTrayToggle.IsChecked = snapshot.Settings.ShowTrayIcon;
            AutoStartToggle.IsChecked = snapshot.Settings.AutoStart;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateContextMenuTitleControls();
        RefreshExplorerIntegrationStatus();
    }

    internal AppSettings ApplyToSettings(AppSettings settings) => settings with
    {
        Language = _selectedLanguageMode,
        ShowTrayIcon = ShowTrayToggle.IsChecked == true,
        AutoStart = AutoStartToggle.IsChecked == true,
        ContextMenuTitle = _committedContextMenuTitle,
    };

    internal void RefreshLocalizedText()
    {
        RenderExplorerIntegrationStatus();
        RefreshUpdateControls();

        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(LanguageComboBox, _selectedLanguageMode);
            SettingsUiHelpers.RefreshSingleComboBox(
                ExplorerMenuStyleComboBox,
                ExplorerIntegrationModeNames.ToCliValue(_selectedExplorerMode));
        }
        finally
        {
            _suppressFormEvents = false;
        }
    }

    internal void TryHandleSaveShortcut()
    {
        if (SaveContextMenuTitleButton.IsEnabled)
        {
            OnSaveContextMenuTitleClick(this, new RoutedEventArgs());
        }
    }

    internal void ShowExplorerRepairResultToast(ExplorerIntegrationRepairResult result)
    {
        if (_host is null)
        {
            return;
        }

        if (result.Success)
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationRepaired"), isError: false);
        }
        else if (result.ErrorCode == "dev-mode-required")
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationDevMode"), isError: true);
        }
        else if (result.ErrorCode == "missing-files")
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationMissingFiles"), isError: true);
        }
        else
        {
            _host.ShowStatus(
                Loc.Format("Str_Settings_Status_ExplorerIntegrationRepairFailed", result.ErrorDetail ?? string.Empty),
                isError: true);
        }
    }

    internal void OnWindowClosed()
    {
        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = null;
    }

    private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || SettingsUiHelpers.GetSelectedComboBoxTag(LanguageComboBox) is not string mode)
        {
            return;
        }

        var normalized = AppLanguageModes.Normalize(mode);
        if (string.Equals(normalized, _selectedLanguageMode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _selectedLanguageMode = normalized;
        _host.LanguageManager.ApplyMode(_selectedLanguageMode);
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_LanguageChanged"));
    }

    private void OnGeneralToggleClick(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null)
        {
            return;
        }

        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_Saved"));
    }

    private void RefreshExplorerIntegrationStatus()
    {
        _explorerIntegrationStatus = ExplorerIntegrationService.Inspect();
        RenderExplorerIntegrationStatus();
    }

    private void RenderExplorerIntegrationStatus()
    {
        var status = _explorerIntegrationStatus ?? ExplorerIntegrationService.Inspect();
        _explorerIntegrationStatus = status;

        string badgeKey;
        string descKey;
        string bgResource;
        string borderResource;
        string fgResource;

        switch (status.State)
        {
            case ExplorerIntegrationState.Registered:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_Ready";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_Ready";
                bgResource = "SuccessBg";
                borderResource = "SuccessBorder";
                fgResource = "SuccessFg";
                break;
            case ExplorerIntegrationState.PathMismatch:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_Mismatch";
                descKey = status.HasBothModesRegistered
                    ? "Str_Settings_General_ExplorerIntegration_Desc_BothRegistered"
                    : "Str_Settings_General_ExplorerIntegration_Desc_Mismatch";
                bgResource = "WarningBg";
                borderResource = "WarningBorder";
                fgResource = "WarningFg";
                break;
            case ExplorerIntegrationState.NotRegistered:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_NotRegistered";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_NotRegistered";
                bgResource = "WarningBg";
                borderResource = "WarningBorder";
                fgResource = "WarningFg";
                break;
            default:
                badgeKey = "Str_Settings_General_ExplorerIntegration_Badge_MissingFiles";
                descKey = "Str_Settings_General_ExplorerIntegration_Desc_MissingFiles";
                bgResource = "NeutralBadgeBg";
                borderResource = "NeutralBadgeBorder";
                fgResource = "NeutralBadgeFg";
                break;
        }

        ExplorerIntegrationBadge.SetResourceReference(Border.BackgroundProperty, bgResource);
        ExplorerIntegrationBadge.SetResourceReference(Border.BorderBrushProperty, borderResource);
        ExplorerIntegrationBadgeText.SetResourceReference(TextBlock.ForegroundProperty, fgResource);
        ExplorerIntegrationBadgeText.Text = Loc.Get(badgeKey);
        ExplorerIntegrationDescText.Text = Loc.Get(descKey);

        _selectedExplorerMode = status.ActiveMode;
        ExplorerMenuStyleRow.Visibility = status.SupportsSparsePackage
            ? Visibility.Visible
            : Visibility.Collapsed;
        ExplorerMenuStyleComboBox.IsEnabled = !_isRepairingExplorerIntegration && (status.CanRegisterClassic || status.CanRegisterSparse);
        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.SelectComboBoxByTag(
                ExplorerMenuStyleComboBox,
                ExplorerIntegrationModeNames.ToCliValue(_selectedExplorerMode));
        }
        finally
        {
            _suppressFormEvents = false;
        }

        RecheckExplorerIntegrationButton.IsEnabled = !_isRepairingExplorerIntegration;
        RestartExplorerButton.IsEnabled = !_isRepairingExplorerIntegration;
        RepairExplorerIntegrationButton.IsEnabled = !_isRepairingExplorerIntegration && status.CanRepair;
        RepairExplorerIntegrationButton.Content = _isRepairingExplorerIntegration
            ? Loc.Get("Str_Settings_General_ExplorerIntegration_Repairing")
            : Loc.Get(status.State == ExplorerIntegrationState.NotRegistered
                ? "Str_Settings_General_ExplorerIntegration_Register"
                : "Str_Settings_General_ExplorerIntegration_Repair");
    }

    private void OnExplorerMenuStyleSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || _isRepairingExplorerIntegration)
        {
            return;
        }

        if (SettingsUiHelpers.GetSelectedComboBoxTag(ExplorerMenuStyleComboBox) is not string tag ||
            !ExplorerIntegrationModeNames.TryParse(tag, out var targetMode))
        {
            return;
        }

        var currentStatus = _explorerIntegrationStatus ?? ExplorerIntegrationService.Inspect();
        if (currentStatus.State == ExplorerIntegrationState.Registered && currentStatus.ActiveMode == targetMode)
        {
            return;
        }

        _ = ExecuteExplorerIntegrationRepairAsync(targetMode);
    }

    private void OnRecheckExplorerIntegrationClick(object sender, RoutedEventArgs e)
    {
        RefreshExplorerIntegrationStatus();
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationChecked"), isError: false);
    }

    private async void OnRepairExplorerIntegrationClick(object sender, RoutedEventArgs e)
    {
        var targetMode = _explorerIntegrationStatus?.SupportsSparsePackage == true
            ? _selectedExplorerMode
            : ExplorerIntegrationMode.ClassicRegistry;
        await ExecuteExplorerIntegrationRepairAsync(targetMode);
    }

    private async Task ExecuteExplorerIntegrationRepairAsync(ExplorerIntegrationMode targetMode)
    {
        if (_host is null || _isRepairingExplorerIntegration)
        {
            return;
        }

        _isRepairingExplorerIntegration = true;
        RenderExplorerIntegrationStatus();
        _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationWorking"));

        var progress = new Progress<ExplorerIntegrationProgress>(update =>
        {
            if (_isRepairingExplorerIntegration)
            {
                _host.ShowProgress(Loc.Format(
                    "Str_Settings_Status_ExplorerIntegrationWorkingProgress",
                    update.Percentage));
            }
        });

        try
        {
            var result = await ExplorerIntegrationService.RepairAsync(
                requestedMode: targetMode,
                allowInProcessPackageRemoval: false,
                allowClassicFallback: false,
                progress: progress);
            if (result.RequiresDetachedRepair)
            {
                _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationRestarting"));
                await Task.Delay(250);
                if (ExplorerIntegrationService.TryLaunchDetachedRepair(result.AppliedMode ?? targetMode, out var launchError))
                {
                    _host.RequestShutdownForRepair();
                    return;
                }

                RefreshExplorerIntegrationStatus();
                _host.ShowStatus(
                    Loc.Format("Str_Settings_Status_ExplorerIntegrationRepairFailed", launchError ?? string.Empty),
                    isError: true);
                return;
            }

            RefreshExplorerIntegrationStatus();
            ShowExplorerRepairResultToast(result);
        }
        finally
        {
            _isRepairingExplorerIntegration = false;
            RenderExplorerIntegrationStatus();
        }
    }

    private void OnRestartExplorerClick(object sender, RoutedEventArgs e)
    {
        _host?.ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmTitle"),
            message: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_ExplorerIntegration_RestartConfirmAction"),
            onConfirm: () => _ = RestartExplorerCoreAsync());
    }

    private async Task RestartExplorerCoreAsync()
    {
        if (_host is null || _isRepairingExplorerIntegration)
        {
            return;
        }

        _isRepairingExplorerIntegration = true;
        RenderExplorerIntegrationStatus();
        _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerRestarting"));
        try
        {
            await ExplorerIntegrationService.RestartExplorerAsync();
            _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerRestarted"), isError: false);
        }
        catch (Exception exception)
        {
            _host.ShowStatus(Loc.Format("Str_Settings_Status_ExplorerRestartFailed", exception.Message), isError: true);
        }
        finally
        {
            _isRepairingExplorerIntegration = false;
            RenderExplorerIntegrationStatus();
        }
    }

    private void OnContextMenuTitleDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFormEvents)
        {
            return;
        }

        UpdateContextMenuTitleControls();
    }

    private void OnDiscardContextMenuTitleClick(object sender, RoutedEventArgs e)
    {
        _suppressFormEvents = true;
        try
        {
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateContextMenuTitleControls();
        _host?.ShowStatus(Loc.Get("Str_Settings_Status_ContextMenuTitleDiscarded"), isError: false);
    }

    private void OnSaveContextMenuTitleClick(object sender, RoutedEventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        var normalized = AppSettings.NormalizeContextMenuTitle(ContextMenuTitleBox.Text);
        if (string.Equals(normalized, AppSettings.DefaultContextMenuTitle, StringComparison.Ordinal))
        {
            normalized = null;
        }

        _committedContextMenuTitle = normalized;
        _suppressFormEvents = true;
        try
        {
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateContextMenuTitleControls();
        _ = _host.PersistSettings(Loc.Get("Str_Settings_Status_ContextMenuTitleSaved"));
    }

    private void UpdateContextMenuTitleControls()
    {
        var draftNormalized = AppSettings.NormalizeContextMenuTitle(ContextMenuTitleBox.Text);
        if (string.Equals(draftNormalized, AppSettings.DefaultContextMenuTitle, StringComparison.Ordinal))
        {
            draftNormalized = null;
        }

        ContextMenuTitlePlaceholder.Visibility = string.IsNullOrEmpty(ContextMenuTitleBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var isDirty = !string.Equals(draftNormalized, _committedContextMenuTitle, StringComparison.Ordinal);
        DiscardContextMenuTitleButton.IsEnabled = isDirty;
        SaveContextMenuTitleButton.IsEnabled = isDirty;
    }

    private void OnOpenConfigDirectoryClick(object sender, RoutedEventArgs e) => _host?.OpenConfigDirectory();

    private void OnOpenLogDirectoryClick(object sender, RoutedEventArgs e) => _host?.OpenLogDirectory();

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

    private void OnOpenGitHubRepoClick(object sender, RoutedEventArgs e)
    {
        try
        {
            ReleaseUpdateService.OpenExternalUrl(ProjectLinks.RepositoryUrl);
        }
        catch (Exception exception)
        {
            _host?.ShowStatus(Loc.Format("Str_Settings_Status_OpenUrlFailed", exception.Message), isError: true);
        }
    }

    private void OnOpenLatestReleaseClick(object sender, RoutedEventArgs e)
    {
        var url = string.IsNullOrWhiteSpace(_latestReleaseUrl)
            ? ProjectLinks.ReleasesUrl
            : _latestReleaseUrl;
        try
        {
            ReleaseUpdateService.OpenExternalUrl(url);
        }
        catch (Exception exception)
        {
            _host?.ShowStatus(Loc.Format("Str_Settings_Status_OpenUrlFailed", exception.Message), isError: true);
        }
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _isCheckingUpdates)
        {
            return;
        }

        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = new CancellationTokenSource();
        var ct = _updateCheckCts.Token;

        _isCheckingUpdates = true;
        RefreshUpdateControls();
        try
        {
            var outcome = await ReleaseUpdateService.CheckForUpdatesAsync(ct);
            switch (outcome.Kind)
            {
                case UpdateCheckOutcomeKind.UpdateAvailable:
                    _latestReleaseVersion = outcome.LatestVersion;
                    _latestReleaseUrl = outcome.ReleaseUrl;
                    _host.ShowStatus(
                        Loc.Format("Str_Settings_Status_UpdateAvailable", outcome.LatestVersion ?? string.Empty),
                        isError: false);
                    break;
                case UpdateCheckOutcomeKind.UpToDate:
                    _latestReleaseVersion = null;
                    _latestReleaseUrl = null;
                    _host.ShowStatus(
                        Loc.Format("Str_Settings_Status_UpToDate", outcome.CurrentVersion),
                        isError: false);
                    break;
                case UpdateCheckOutcomeKind.NoPublishedRelease:
                    _latestReleaseVersion = null;
                    _latestReleaseUrl = null;
                    _host.ShowStatus(
                        Loc.Format("Str_Settings_Status_NoReleasePublished", outcome.CurrentVersion),
                        isError: false);
                    break;
                default:
                    _host.ShowStatus(
                        Loc.Format("Str_Settings_Status_UpdateCheckFailed", outcome.ErrorMessage ?? string.Empty),
                        isError: true);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _isCheckingUpdates = false;
            RefreshUpdateControls();
        }
    }

    private void RefreshUpdateControls()
    {
        CheckUpdatesButton.IsEnabled = !_isCheckingUpdates;
        CheckUpdatesButton.Content = _isCheckingUpdates
            ? Loc.Get("Str_Settings_General_About_Checking")
            : Loc.Get("Str_Settings_General_About_CheckUpdates");

        if (!string.IsNullOrWhiteSpace(_latestReleaseVersion))
        {
            OpenLatestReleaseButton.Content = Loc.Format("Str_Settings_General_About_Download", _latestReleaseVersion);
            OpenLatestReleaseButton.Visibility = Visibility.Visible;
        }
        else
        {
            OpenLatestReleaseButton.Visibility = Visibility.Collapsed;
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
