using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

/// <summary>
/// Owns the update lifecycle (scheduled checks, download, verification, installer launch) on the UI thread
/// so the tray menu and the settings page render the same state.
/// </summary>
internal sealed class UpdateCoordinator : IDisposable
{
    private static readonly TimeSpan InitialCheckDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan DueCheckInterval = TimeSpan.FromHours(1);

    private readonly Action _onInstallerFinished;
    private readonly DispatcherTimer _timer;
    private readonly string _currentVersion = AppVersionHelper.GetDisplayVersion();
    private UpdateState _state;
    private UpdateStatus _status = UpdateStatus.Empty;
    private CancellationTokenSource? _checkCts;
    private CancellationTokenSource? _downloadCts;
    private DownloadedInstaller? _downloaded;
    private bool _autoCheckEnabled;
    private bool _disposed;

    public UpdateCoordinator(Dispatcher dispatcher, Action onInstallerFinished)
    {
        _onInstallerFinished = onInstallerFinished;
        _state = UpdateStateStore.Load();
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _timer.Tick += OnTimerTick;
    }

    public event Action<UpdateStatus>? StatusChanged;

    public UpdateStatus Status => _status;

    public string ReleaseNotesUrl => _status.Release?.ReleaseUrl ?? ProjectLinks.ReleasesUrl;

    public string BrowserDownloadUrl => _status.Release?.Installer?.DownloadUrl ?? ReleaseNotesUrl;

    public void Start(bool autoCheckEnabled)
    {
        var currentVersion = _currentVersion;
        _ = Task.Run(() => UpdatePackageDownloader.CleanupStale(currentVersion, targetVersion: null));
        ApplyAutoCheckSetting(autoCheckEnabled);
    }

    public void ApplyAutoCheckSetting(bool enabled)
    {
        if (_disposed || enabled == _autoCheckEnabled)
        {
            return;
        }

        _autoCheckEnabled = enabled;
        _timer.Stop();
        if (enabled)
        {
            _timer.Interval = InitialCheckDelay;
            _timer.Start();
        }
    }

    public Task<UpdateCheckOutcome?> CheckNowAsync() => CheckAsync(isManual: true);

    public void SkipOfferedVersion()
    {
        if (_status.Release?.LatestVersion is not { } version || _status.Phase == UpdatePhase.Installing)
        {
            return;
        }

        _downloadCts?.Cancel();
        _state = _state with { SkippedVersion = version };
        UpdateStateStore.Save(_state);
        UpdatePackageDownloader.TryDelete(_downloaded?.Path);
        _downloaded = null;
        SetStatus(UpdateStatus.Empty);
    }

    public async void StartDownload()
    {
        if (_status is not { Phase: UpdatePhase.Available, CanInstallInApp: true, Release: { } release })
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _downloadCts = cts;
        SetStatus(_status with
        {
            Phase = UpdatePhase.Downloading,
            Progress = new UpdateDownloadProgress(0, release.Installer is { Size: > 0 } asset ? asset.Size : null, false),
            Problem = UpdateProblem.None,
            ProblemDetail = null,
        });

        var progress = new Progress<UpdateDownloadProgress>(update =>
        {
            if (ReferenceEquals(_downloadCts, cts))
            {
                SetStatus(_status with
                {
                    Phase = update.IsVerifying ? UpdatePhase.Verifying : UpdatePhase.Downloading,
                    Progress = update,
                });
            }
        });

        try
        {
            var downloaded = await UpdatePackageDownloader.DownloadAsync(release, progress, cts.Token);
            _downloadCts = null;
            _downloaded = downloaded;
            SetStatus(_status with { Phase = UpdatePhase.ReadyToInstall, Progress = null });
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            _downloadCts = null;
            if (_status.Release is not null)
            {
                SetStatus(_status with { Phase = UpdatePhase.Available, Progress = null });
            }
        }
        catch (UpdateFailureException failure)
        {
            _downloadCts = null;
            LogFailure("download", failure);
            SetStatus(_status with
            {
                Phase = UpdatePhase.Available,
                Progress = null,
                Problem = failure.Problem,
                ProblemDetail = failure.Detail,
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _downloadCts = null;
            AppLogStore.AppendTimestampedError("update-error.log", "download", exception);
            SetStatus(_status with
            {
                Phase = UpdatePhase.Available,
                Progress = null,
                Problem = UpdateProblem.DownloadFailed,
                ProblemDetail = exception.Message,
            });
        }
        finally
        {
            cts.Dispose();
        }
    }

    public void CancelDownload() => _downloadCts?.Cancel();

    public async void Install()
    {
        if (_status.Phase != UpdatePhase.ReadyToInstall || _downloaded is not { } downloaded)
        {
            return;
        }

        SetStatus(_status with { Phase = UpdatePhase.Installing, Problem = UpdateProblem.None, ProblemDetail = null });
        try
        {
            if (!File.Exists(downloaded.Path))
            {
                throw new UpdateFailureException(UpdateProblem.DownloadFailed);
            }

            await UpdatePackageVerifier.VerifyAsync(downloaded.Path, downloaded.Sha256, CancellationToken.None);
        }
        catch (UpdateFailureException failure)
        {
            LogFailure("verify", failure);
            UpdatePackageDownloader.TryDelete(downloaded.Path);
            _downloaded = null;
            SetStatus(_status with { Phase = UpdatePhase.Available, Problem = failure.Problem, ProblemDetail = failure.Detail });
            return;
        }
        catch (IOException exception)
        {
            _downloaded = null;
            SetStatus(_status with { Phase = UpdatePhase.Available, Problem = UpdateProblem.DownloadFailed, ProblemDetail = exception.Message });
            return;
        }

        int exitCode;
        try
        {
            exitCode = await UpdateInstaller.RunAsync(downloaded.Path);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            AppLogStore.AppendTimestampedError("update-error.log", "install", exception);
            SetStatus(_status with { Phase = UpdatePhase.ReadyToInstall, Problem = UpdateProblem.InstallFailed, ProblemDetail = exception.Message });
            return;
        }

        switch (UpdateInstallerExit.Classify(exitCode))
        {
            case UpdateInstallerExitKind.Succeeded:
                // The installer normally closes this process first; reaching here means it finished while we kept running.
                _onInstallerFinished();
                break;
            case UpdateInstallerExitKind.Canceled:
                SetStatus(_status with { Phase = UpdatePhase.ReadyToInstall, Problem = UpdateProblem.InstallCanceled });
                break;
            default:
                SetStatus(_status with
                {
                    Phase = UpdatePhase.ReadyToInstall,
                    Problem = UpdateProblem.InstallFailed,
                    ProblemDetail = exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
                });
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _checkCts?.Cancel();
        _downloadCts?.Cancel();
        StatusChanged = null;
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Interval = DueCheckInterval;
        if (!_autoCheckEnabled || !UpdateCheckSchedule.IsAutoCheckDue(_state.LastCheckUtc, DateTimeOffset.UtcNow))
        {
            return;
        }

        await CheckAsync(isManual: false);
    }

    private async Task<UpdateCheckOutcome?> CheckAsync(bool isManual)
    {
        if (_disposed || _checkCts is not null || _status.Phase is not (UpdatePhase.Idle or UpdatePhase.Available or UpdatePhase.ReadyToInstall))
        {
            return null;
        }

        var cts = new CancellationTokenSource();
        _checkCts = cts;
        var previous = _status;
        SetStatus(_status with { Phase = UpdatePhase.Checking });

        UpdateCheckOutcome outcome;
        try
        {
            outcome = await ReleaseUpdateService.CheckForUpdatesAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            SetStatus(previous);
            return null;
        }
        finally
        {
            _checkCts = null;
            cts.Dispose();
        }

        if (_disposed)
        {
            return null;
        }

        _state = _state with { LastCheckUtc = DateTimeOffset.UtcNow };
        UpdateStateStore.Save(_state);

        switch (outcome.Kind)
        {
            case UpdateCheckOutcomeKind.UpdateAvailable when outcome.Release is { } release:
                ApplyAvailableRelease(release, previous, isManual);
                break;
            case UpdateCheckOutcomeKind.UpToDate:
            case UpdateCheckOutcomeKind.NoPublishedRelease:
                _downloaded = null;
                SetStatus(UpdateStatus.Empty);
                break;
            default:
                SetStatus(previous);
                break;
        }

        return outcome;
    }

    private void ApplyAvailableRelease(ReleaseCheckResult release, UpdateStatus previous, bool isManual)
    {
        var latest = release.LatestVersion;
        if (!UpdateCheckSchedule.ShouldNotify(latest, _state.SkippedVersion, isManual))
        {
            SetStatus(previous.Release is not null &&
                !UpdateCheckSchedule.IsSkipped(previous.Release.LatestVersion, _state.SkippedVersion)
                    ? previous
                    : UpdateStatus.Empty);
            return;
        }

        var sameVersion = string.Equals(previous.Release?.LatestVersion, latest, StringComparison.OrdinalIgnoreCase);
        if (!sameVersion)
        {
            _downloaded = null;
        }

        var ready = sameVersion && _downloaded is not null && previous.Phase == UpdatePhase.ReadyToInstall;
        SetStatus(new UpdateStatus(
            Phase: ready ? UpdatePhase.ReadyToInstall : UpdatePhase.Available,
            Release: release,
            IsSkipped: UpdateCheckSchedule.IsSkipped(latest, _state.SkippedVersion),
            CanInstallInApp: release.HasInstallableAssets &&
                UpdatePackageVerifier.HasTrustedSigners &&
                UpdateInstaller.IsRunningFromInstallLocation,
            Progress: null,
            Problem: sameVersion ? previous.Problem : UpdateProblem.None,
            ProblemDetail: sameVersion ? previous.ProblemDetail : null));
    }

    private void SetStatus(UpdateStatus status)
    {
        if (_disposed || status == _status)
        {
            return;
        }

        _status = status;
        StatusChanged?.Invoke(status);
    }

    private static void LogFailure(string category, UpdateFailureException failure) =>
        AppLogStore.AppendTimestampedError("update-error.log", $"{category}:{failure.Problem}", failure);
}
