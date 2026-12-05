using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

internal enum UpdatePhase
{
    Idle,
    Checking,
    Available,
    Downloading,
    Verifying,
    ReadyToInstall,
    Installing,
}

/// <param name="Release">Newer release being offered; <c>null</c> when there is nothing to show.</param>
/// <param name="IsSkipped">The offered version was skipped earlier and only shows because of a manual check.</param>
/// <param name="CanInstallInApp">Assets, a trusted signer and an installer-managed location are all present.</param>
internal sealed record UpdateStatus(
    UpdatePhase Phase,
    ReleaseCheckResult? Release,
    bool IsSkipped,
    bool CanInstallInApp,
    UpdateDownloadProgress? Progress,
    UpdateProblem Problem,
    string? ProblemDetail)
{
    public static UpdateStatus Empty { get; } = new(UpdatePhase.Idle, null, false, false, null, UpdateProblem.None, null);

    public string? AvailableVersion => Release?.LatestVersion;

    public bool ShowsTrayEntry => Release is not null && !IsSkipped;

    public bool IsBusy => Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Verifying or UpdatePhase.Installing;

    public bool IsTransferring => Phase is UpdatePhase.Downloading or UpdatePhase.Verifying;
}
