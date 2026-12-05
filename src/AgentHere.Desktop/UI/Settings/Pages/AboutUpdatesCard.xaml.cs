using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Diagnostics;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell.Updates;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class AboutUpdatesCard : System.Windows.Controls.UserControl
{
    private enum CardAction
    {
        None,
        OpenReleaseNotes,
        OpenReleasePage,
        BrowserDownload,
        Download,
        CancelDownload,
        Install,
    }

    private ISettingsPageHost? _host;
    private UpdateBindings? _updates;
    private UpdateStatus _status = UpdateStatus.Empty;
    private CardAction _primaryAction;
    private CardAction _secondaryAction;
    private double _progressFraction;

    public AboutUpdatesCard()
    {
        InitializeComponent();
        AboutVersionTitleText.Text = $"AgentHere v{AppVersionHelper.GetDisplayVersion()}";
    }

    internal void Initialize(ISettingsPageHost host, UpdateBindings updates)
    {
        _host = host;
        _updates = updates;
        updates.Coordinator.StatusChanged += OnStatusChanged;
        Render(updates.Coordinator.Status);
    }

    internal void Detach()
    {
        if (_updates is not null)
        {
            _updates.Coordinator.StatusChanged -= OnStatusChanged;
        }
    }

    internal void RefreshLocalizedText() => Render(_status);

    private void OnStatusChanged(UpdateStatus status) => Render(status);

    private void Render(UpdateStatus status)
    {
        _status = status;
        var isChecking = status.Phase == UpdatePhase.Checking;
        CheckUpdatesButton.IsEnabled = !status.IsBusy;
        CheckUpdatesButton.Content = Loc.Get(isChecking
            ? "Str_Settings_General_About_Checking"
            : "Str_Settings_General_About_CheckUpdates");

        if (status.Release?.LatestVersion is not { } version)
        {
            UpdatePanel.Visibility = Visibility.Collapsed;
            return;
        }

        UpdatePanel.Visibility = Visibility.Visible;
        UpdateTitleText.Text = Loc.Format("Str_Settings_General_Update_Title", version);
        RenderStatusLine(status);
        RenderActions(status);
        RenderProgress(status);
    }

    private void RenderStatusLine(UpdateStatus status)
    {
        var isProblem = status.Problem is not (UpdateProblem.None or UpdateProblem.InstallCanceled);
        var text = status.Phase switch
        {
            UpdatePhase.Downloading => FormatDownloadProgress(status.Progress),
            UpdatePhase.Verifying => Loc.Get("Str_Settings_General_Update_Verifying"),
            UpdatePhase.Installing => Loc.Get("Str_Settings_General_Update_Installing"),
            UpdatePhase.ReadyToInstall when status.Problem == UpdateProblem.None => Loc.Get("Str_Settings_General_Update_Ready"),
            _ => DescribeProblem(status.Problem, status.ProblemDetail),
        };

        UpdateStatusText.Text = text ?? string.Empty;
        UpdateStatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        UpdateStatusText.SetResourceReference(
            TextBlock.ForegroundProperty,
            isProblem && !status.IsTransferring ? "DangerFg" : "TextSecondary");
    }

    private void RenderActions(UpdateStatus status)
    {
        var hasProblem = status.Problem is not UpdateProblem.None;
        var showSkip = !status.IsSkipped;
        if (!status.CanInstallInApp)
        {
            SetActions(CardAction.None, CardAction.OpenReleasePage, showSkip);
        }
        else
        {
            switch (status.Phase)
            {
                case UpdatePhase.Downloading:
                case UpdatePhase.Verifying:
                    SetActions(CardAction.BrowserDownload, CardAction.CancelDownload, showSkip: false);
                    break;
                case UpdatePhase.ReadyToInstall:
                case UpdatePhase.Installing:
                    SetActions(CardAction.OpenReleaseNotes, CardAction.Install, showSkip && status.Phase != UpdatePhase.Installing);
                    break;
                default:
                    SetActions(
                        hasProblem ? CardAction.BrowserDownload : CardAction.OpenReleaseNotes,
                        CardAction.Download,
                        showSkip);
                    break;
            }
        }

        var isLocked = status.Phase is UpdatePhase.Checking or UpdatePhase.Installing;
        SkipVersionButton.IsEnabled = !isLocked;
        SecondaryActionButton.IsEnabled = status.Phase != UpdatePhase.Checking;
        PrimaryActionButton.IsEnabled = !isLocked && status.Phase != UpdatePhase.Verifying;

        if (_primaryAction == CardAction.Download && hasProblem)
        {
            PrimaryActionButton.Content = Loc.Get("Str_Settings_General_Update_Retry");
        }
    }

    private void SetActions(CardAction secondary, CardAction primary, bool showSkip)
    {
        _secondaryAction = secondary;
        _primaryAction = primary;
        SkipVersionButton.Visibility = showSkip ? Visibility.Visible : Visibility.Collapsed;

        SecondaryActionButton.Visibility = secondary == CardAction.None ? Visibility.Collapsed : Visibility.Visible;
        SecondaryActionButton.Content = GetActionText(secondary);

        PrimaryActionButton.Content = GetActionText(primary);
        PrimaryActionButton.SetResourceReference(
            StyleProperty,
            primary == CardAction.CancelDownload ? "SecondaryButtonStyle" : "PrimaryButtonStyle");
    }

    private static string GetActionText(CardAction action) => action switch
    {
        CardAction.OpenReleaseNotes => Loc.Get("Str_Settings_General_Update_ReleaseNotes"),
        CardAction.OpenReleasePage => Loc.Get("Str_Settings_General_Update_OpenReleasePage"),
        CardAction.BrowserDownload => Loc.Get("Str_Settings_General_Update_BrowserDownload"),
        CardAction.Download => Loc.Get("Str_Settings_General_Update_DownloadInstall"),
        CardAction.CancelDownload => Loc.Get("Str_Settings_General_Update_CancelDownload"),
        CardAction.Install => Loc.Get("Str_Settings_General_Update_InstallRestart"),
        _ => string.Empty,
    };

    private void RenderProgress(UpdateStatus status)
    {
        var progress = status.Progress;
        if (!status.IsTransferring || progress is not { } value)
        {
            ProgressTrack.Visibility = Visibility.Collapsed;
            return;
        }

        _progressFraction = status.Phase == UpdatePhase.Verifying
            ? 1d
            : value.TotalBytes is long total and > 0
                ? Math.Clamp((double)value.ReceivedBytes / total, 0d, 1d)
                : 0d;
        ProgressTrack.Visibility = Visibility.Visible;
        UpdateProgressFill();
    }

    private void OnProgressTrackSizeChanged(object sender, SizeChangedEventArgs e) => UpdateProgressFill();

    private void UpdateProgressFill() =>
        ProgressFill.Width = Math.Max(0d, ProgressTrack.ActualWidth * _progressFraction);

    private static string FormatDownloadProgress(UpdateDownloadProgress? progress)
    {
        if (progress is not { } value)
        {
            return Loc.Format("Str_Settings_General_Update_DownloadingBytes", FormatSize(0));
        }

        if (value.TotalBytes is long total and > 0)
        {
            var percent = (int)Math.Clamp(Math.Floor(value.ReceivedBytes * 100d / total), 0d, 100d);
            return Loc.Format(
                "Str_Settings_General_Update_Downloading",
                percent,
                FormatSize(value.ReceivedBytes),
                FormatSize(total));
        }

        return Loc.Format("Str_Settings_General_Update_DownloadingBytes", FormatSize(value.ReceivedBytes));
    }

    private static string FormatSize(long bytes) => bytes >= 1024 * 1024
        ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024d * 1024d))
        : string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024d);

    private static string? DescribeProblem(UpdateProblem problem, string? detail) => problem switch
    {
        UpdateProblem.DownloadFailed => string.IsNullOrWhiteSpace(detail)
            ? Loc.Get("Str_Settings_General_Update_DownloadFailedPlain")
            : Loc.Format("Str_Settings_General_Update_DownloadFailed", detail),
        UpdateProblem.DownloadStalled => Loc.Get("Str_Settings_General_Update_DownloadStalled"),
        UpdateProblem.ChecksumMissing => Loc.Get("Str_Settings_General_Update_ChecksumMissing"),
        UpdateProblem.ChecksumMismatch => Loc.Get("Str_Settings_General_Update_ChecksumMismatch"),
        UpdateProblem.SignatureInvalid => Loc.Get("Str_Settings_General_Update_SignatureInvalid"),
        UpdateProblem.SignerUntrusted => Loc.Get("Str_Settings_General_Update_SignerUntrusted"),
        UpdateProblem.InstallCanceled => Loc.Get("Str_Settings_General_Update_Canceled"),
        UpdateProblem.InstallFailed => Loc.Format("Str_Settings_General_Update_InstallFailed", detail ?? string.Empty),
        _ => null,
    };

    private void OnPrimaryActionClick(object sender, RoutedEventArgs e) => RunAction(_primaryAction);

    private void OnSecondaryActionClick(object sender, RoutedEventArgs e) => RunAction(_secondaryAction);

    private void RunAction(CardAction action)
    {
        if (_updates is null)
        {
            return;
        }

        var coordinator = _updates.Coordinator;
        switch (action)
        {
            case CardAction.OpenReleaseNotes:
            case CardAction.OpenReleasePage:
                OpenUrl(coordinator.ReleaseNotesUrl);
                break;
            case CardAction.BrowserDownload:
                OpenUrl(coordinator.BrowserDownloadUrl);
                break;
            case CardAction.Download:
                coordinator.StartDownload();
                break;
            case CardAction.CancelDownload:
                coordinator.CancelDownload();
                break;
            case CardAction.Install:
                ConfirmAndInstall(coordinator);
                break;
        }
    }

    private void ConfirmAndInstall(UpdateCoordinator coordinator)
    {
        if (_host is null || _updates?.HasUnsentLauncherText() != true)
        {
            coordinator.Install();
            return;
        }

        _host.ShowConfirmModal(
            title: Loc.Get("Str_Settings_General_Update_ConfirmTitle"),
            message: Loc.Get("Str_Settings_General_Update_ConfirmMessage"),
            actionText: Loc.Get("Str_Settings_General_Update_InstallRestart"),
            onConfirm: coordinator.Install);
    }

    private void OnSkipVersionClick(object sender, RoutedEventArgs e)
    {
        if (_updates?.Coordinator is not { } coordinator || coordinator.Status.AvailableVersion is not { } version)
        {
            return;
        }

        coordinator.SkipOfferedVersion();
        _host?.ShowStatus(Loc.Format("Str_Settings_Status_UpdateSkipped", version), isError: false);
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        if (_host is null || _updates is null)
        {
            return;
        }

        var outcome = await _updates.Coordinator.CheckNowAsync();
        if (outcome is null)
        {
            return;
        }

        switch (outcome.Kind)
        {
            case UpdateCheckOutcomeKind.UpdateAvailable:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_UpdateAvailable", outcome.LatestVersion ?? string.Empty), isError: false);
                break;
            case UpdateCheckOutcomeKind.UpToDate:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_UpToDate", outcome.CurrentVersion), isError: false);
                break;
            case UpdateCheckOutcomeKind.NoPublishedRelease:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_NoReleasePublished", outcome.CurrentVersion), isError: false);
                break;
            default:
                _host.ShowStatus(Loc.Format("Str_Settings_Status_UpdateCheckFailed", outcome.ErrorMessage ?? string.Empty), isError: true);
                break;
        }
    }

    private void OnOpenGitHubRepoClick(object sender, RoutedEventArgs e) => OpenUrl(ProjectLinks.RepositoryUrl);

    private void OpenUrl(string url)
    {
        try
        {
            ReleaseUpdateService.OpenExternalUrl(url);
        }
        catch (Exception exception)
        {
            _host?.ShowStatus(Loc.Format("Str_Settings_Status_OpenUrlFailed", exception.Message), isError: true);
        }
    }
}
