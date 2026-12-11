using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class GeneralPage : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private string _selectedLanguageMode = AppLanguageModes.System;
    private string? _committedContextMenuTitle;
    private bool _suppressFormEvents;
    private bool _isExplorerOperationBusy;
    private ExplorerIntegrationAction? _activeExplorerAction;
    private ExplorerIntegrationMode _selectedExplorerMode = ExplorerIntegrationMode.SparsePackage;
    private ExplorerIntegrationMode? _pendingExplorerMode;
    private ExplorerIntegrationMode? _preferredUnregisteredMode;
    private ExplorerIntegrationStatus? _explorerIntegrationStatus;

    public GeneralPage()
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
            _selectedLanguageMode = AppLanguageModes.Normalize(snapshot.Settings.Language);
            _committedContextMenuTitle = AppSettings.NormalizeContextMenuTitle(snapshot.Settings.ContextMenuTitle);

            SettingsUiHelpers.SelectComboBoxByTag(LanguageComboBox, _selectedLanguageMode);
            ContextMenuTitleBox.Text = _committedContextMenuTitle ?? string.Empty;
            ShowTrayToggle.IsChecked = snapshot.Settings.ShowTrayIcon;
            AutoStartToggle.IsChecked = snapshot.Settings.AutoStart;
            SendToToggle.IsChecked = snapshot.Settings.SendToShortcut;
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
        SendToShortcut = SendToToggle.IsChecked == true,
        ContextMenuTitle = _committedContextMenuTitle,
    };

    internal void RefreshLocalizedText()
    {
        RenderExplorerIntegrationStatus();

        _suppressFormEvents = true;
        try
        {
            SettingsUiHelpers.RefreshSingleComboBox(LanguageComboBox, _selectedLanguageMode);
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

        if (result.Action == ExplorerIntegrationAction.Unregister)
        {
            if (result.Success)
            {
                _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationUnregistered"), isError: false);
            }
            else if (result.ErrorCode == "timeout")
            {
                _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationUnregisterTimeout"), isError: true);
            }
            else
            {
                ShowUnregisterFailedStatus(result.ErrorDetail);
            }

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
        else if (result.ErrorCode == "timeout")
        {
            _host.ShowStatus(Loc.Get("Str_Settings_Status_ExplorerIntegrationTimeout"), isError: true);
        }
        else
        {
            ShowRepairFailedStatus(result.ErrorDetail);
        }
    }

    private void ShowRepairFailedStatus(string? detail)
    {
        _host?.ShowStatus(
            string.IsNullOrWhiteSpace(detail)
                ? Loc.Get("Str_Settings_Status_ExplorerIntegrationRepairFailedUnknown")
                : Loc.Format("Str_Settings_Status_ExplorerIntegrationRepairFailed", detail),
            isError: true);
    }

    private void ShowUnregisterFailedStatus(string? detail)
    {
        _host?.ShowStatus(
            string.IsNullOrWhiteSpace(detail)
                ? Loc.Get("Str_Settings_Status_ExplorerIntegrationUnregisterFailedUnknown")
                : Loc.Format("Str_Settings_Status_ExplorerIntegrationUnregisterFailed", detail),
            isError: true);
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
                bgResource = "NeutralBadgeBg";
                borderResource = "NeutralBadgeBorder";
                fgResource = "NeutralBadgeFg";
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

        _selectedExplorerMode = _pendingExplorerMode
            ?? (!status.HasAnyRegistration && _preferredUnregisteredMode.HasValue
                ? _preferredUnregisteredMode.Value
                : status.ActiveMode);
        ExplorerMenuStyleRow.Visibility = status.SupportsSparsePackage
            ? Visibility.Visible
            : Visibility.Collapsed;
        ExplorerMenuStyleModernRadio.IsEnabled = !_isExplorerOperationBusy && status.CanRegisterSparse;
        ExplorerMenuStyleClassicRadio.IsEnabled = !_isExplorerOperationBusy && status.CanRegisterClassic;
        _suppressFormEvents = true;
        try
        {
            ExplorerMenuStyleModernRadio.IsChecked = _selectedExplorerMode == ExplorerIntegrationMode.SparsePackage;
            ExplorerMenuStyleClassicRadio.IsChecked = _selectedExplorerMode == ExplorerIntegrationMode.ClassicRegistry;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        var emphasizeRepair = status.CanRepair && status.State != ExplorerIntegrationState.Registered;
        RepairExplorerIntegrationButton.SetResourceReference(
            StyleProperty,
            emphasizeRepair ? "PrimaryButtonStyle" : "SecondaryButtonStyle");
        RepairExplorerIntegrationButton.Padding = emphasizeRepair
            ? new Thickness(11, 6, 11, 6)
            : new Thickness(10, 6, 10, 6);

        RecheckExplorerIntegrationButton.IsEnabled = !_isExplorerOperationBusy;
        RestartExplorerButton.IsEnabled = !_isExplorerOperationBusy;
        RepairExplorerIntegrationButton.IsEnabled = !_isExplorerOperationBusy && status.CanRepair;
        RepairExplorerIntegrationButton.Content = _isExplorerOperationBusy && _activeExplorerAction == ExplorerIntegrationAction.Register
            ? Loc.Get("Str_Settings_General_ExplorerIntegration_Repairing")
            : Loc.Get(status.State == ExplorerIntegrationState.NotRegistered
                ? "Str_Settings_General_ExplorerIntegration_Register"
                : "Str_Settings_General_ExplorerIntegration_Repair");

        UnregisterExplorerIntegrationButton.Visibility = status.HasAnyRegistration
            ? Visibility.Visible
            : Visibility.Collapsed;
        UnregisterExplorerIntegrationButton.IsEnabled = !_isExplorerOperationBusy && status.HasAnyRegistration;
        UnregisterExplorerIntegrationButton.Content = _isExplorerOperationBusy && _activeExplorerAction == ExplorerIntegrationAction.Unregister
            ? Loc.Get("Str_Settings_General_ExplorerIntegration_Repairing")
            : Loc.Get("Str_Settings_General_ExplorerIntegration_Unregister");
    }

    private void OnExplorerMenuStyleRadioChecked(object sender, RoutedEventArgs e)
    {
        if (_suppressFormEvents || _host is null || _isExplorerOperationBusy)
        {
            return;
        }

        if (sender is not System.Windows.Controls.RadioButton { Tag: string tag } ||
            !ExplorerIntegrationModeNames.TryParse(tag, out var targetMode))
        {
            return;
        }

        var currentStatus = _explorerIntegrationStatus ?? ExplorerIntegrationService.Inspect();
        if (!currentStatus.HasAnyRegistration)
        {
            _preferredUnregisteredMode = targetMode;
            _selectedExplorerMode = targetMode;
            return;
        }

        var isRegisteredInTargetMode = currentStatus.State == ExplorerIntegrationState.Registered &&
            currentStatus.ActiveMode == targetMode;
        if (!ExplorerIntegrationPolicy.ShouldConfirmModeSwitch(currentStatus.HasAnyRegistration, isRegisteredInTargetMode))
        {
            return;
        }

        // Keep the segmented control on the active mode until the user confirms.
        RenderExplorerIntegrationStatus();

        var modeName = Loc.Get(targetMode == ExplorerIntegrationMode.ClassicRegistry
            ? "Str_Settings_General_ExplorerIntegration_Mode_Classic"
            : "Str_Settings_General_ExplorerIntegration_Mode_Modern");
        var willRestartApp = ExplorerIntegrationService.WillRepairRequireAppRestart(currentStatus, targetMode);
        _host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ExplorerIntegration_SwitchModeConfirmTitle"),
            message: Loc.Format(
                willRestartApp
                    ? "Str_Settings_General_ExplorerIntegration_SwitchModeConfirmMessageRestart"
                    : "Str_Settings_General_ExplorerIntegration_SwitchModeConfirmMessage",
                modeName),
            actionText: Loc.Get("Str_Settings_General_ExplorerIntegration_SwitchModeConfirmAction"),
            onConfirm: () => _ = ExecuteExplorerIntegrationRepairAsync(targetMode),
            isDestructive: false,
            onCancel: RenderExplorerIntegrationStatus);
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

    private void OnUnregisterExplorerIntegrationClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _isExplorerOperationBusy)
        {
            return;
        }

        var currentStatus = _explorerIntegrationStatus ?? ExplorerIntegrationService.Inspect();
        if (!currentStatus.HasAnyRegistration)
        {
            RefreshExplorerIntegrationStatus();
            return;
        }

        var willRestartApp = currentStatus.SupportsSparsePackage && !string.IsNullOrWhiteSpace(currentStatus.PackageFullName);
        _host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_ExplorerIntegration_UnregisterConfirmTitle"),
            message: Loc.Get(willRestartApp
                ? "Str_Settings_General_ExplorerIntegration_UnregisterConfirmMessageRestart"
                : "Str_Settings_General_ExplorerIntegration_UnregisterConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_ExplorerIntegration_UnregisterConfirmAction"),
            onConfirm: () => _ = ExecuteExplorerIntegrationUnregisterAsync());
    }

    private async Task ExecuteExplorerIntegrationRepairAsync(ExplorerIntegrationMode targetMode)
    {
        if (_host is null || _isExplorerOperationBusy)
        {
            return;
        }

        _isExplorerOperationBusy = true;
        _activeExplorerAction = ExplorerIntegrationAction.Register;
        _pendingExplorerMode = targetMode;
        RenderExplorerIntegrationStatus();
        _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationWorking"));

        var progress = new Progress<ExplorerIntegrationProgress>(update =>
        {
            if (_isExplorerOperationBusy && _activeExplorerAction == ExplorerIntegrationAction.Register)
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
                ShowRepairFailedStatus(launchError);
                return;
            }

            if (result.Success)
            {
                _preferredUnregisteredMode = null;
            }

            RefreshExplorerIntegrationStatus();
            ShowExplorerRepairResultToast(result);
        }
        finally
        {
            _isExplorerOperationBusy = false;
            _activeExplorerAction = null;
            _pendingExplorerMode = null;
            RenderExplorerIntegrationStatus();
        }
    }

    private async Task ExecuteExplorerIntegrationUnregisterAsync()
    {
        if (_host is null || _isExplorerOperationBusy)
        {
            return;
        }

        var previousMode = _explorerIntegrationStatus?.ActiveMode;
        _isExplorerOperationBusy = true;
        _activeExplorerAction = ExplorerIntegrationAction.Unregister;
        RenderExplorerIntegrationStatus();
        _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationUnregistering"));

        try
        {
            var result = await ExplorerIntegrationService.UnregisterAsync(
                keepCliAlias: true,
                allowInProcessPackageRemoval: false);
            if (result.RequiresDetachedRepair)
            {
                _host.ShowProgress(Loc.Get("Str_Settings_Status_ExplorerIntegrationUnregisterRestarting"));
                await Task.Delay(250);
                if (ExplorerIntegrationService.TryLaunchDetachedUnregister(out var launchError))
                {
                    _host.RequestShutdownForRepair();
                    return;
                }

                RefreshExplorerIntegrationStatus();
                ShowUnregisterFailedStatus(launchError);
                return;
            }

            if (result.Success && previousMode.HasValue)
            {
                _preferredUnregisteredMode = previousMode.Value;
            }

            RefreshExplorerIntegrationStatus();
            ShowExplorerRepairResultToast(result);
        }
        finally
        {
            _isExplorerOperationBusy = false;
            _activeExplorerAction = null;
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
        if (_host is null || _isExplorerOperationBusy)
        {
            return;
        }

        _isExplorerOperationBusy = true;
        _activeExplorerAction = null;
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
            _isExplorerOperationBusy = false;
            _activeExplorerAction = null;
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
}
