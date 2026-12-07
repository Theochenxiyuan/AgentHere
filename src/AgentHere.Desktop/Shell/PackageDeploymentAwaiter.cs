using AgentHere.Core.Activation;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace AgentHere.Desktop.Shell;

internal sealed record PackageDeploymentOutcome(
    bool Succeeded,
    int HResult,
    string? ErrorText,
    DeploymentWaitOutcome WaitOutcome);

internal static class PackageDeploymentAwaiter
{
    private const string LogFileName = "explorer-deployment.log";
    private const int HResultFail = unchecked((int)0x80004005);
    private const int HResultCancelled = unchecked((int)0x800704C7);
    private const int HResultTimeout = unchecked((int)0x800705B4);

    public static async Task<PackageDeploymentOutcome> WaitAsync(
        IAsyncOperationWithProgress<DeploymentResult, DeploymentProgress> operation,
        string operationName,
        Func<bool> isApplied,
        IProgress<ExplorerIntegrationProgress>? progress = null)
    {
        var completion = new TaskCompletionSource<PackageDeploymentOutcome>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        if (progress is not null)
        {
            var lastReported = -1;
            operation.Progress = (_, info) =>
            {
                var percent = Math.Clamp((int)info.percentage, 0, 100);
                if (Interlocked.Exchange(ref lastReported, percent) != percent)
                {
                    progress.Report(new ExplorerIntegrationProgress(percent));
                }
            };
        }

        operation.Completed = (op, status) => completion.TrySetResult(ReadOutcome(op, status));

        var waited = await DeploymentCompletionWatchdog.WaitAsync(
            completion.Task,
            isApplied,
            DeploymentWaitOptions.Default);

        switch (waited.Outcome)
        {
            case DeploymentWaitOutcome.Completed:
                return waited.Result!;

            case DeploymentWaitOutcome.AppliedWithoutCompletion:
                WriteLog($"{operationName}: completion was not delivered; the package state already reflects the change.");
                progress?.Report(new ExplorerIntegrationProgress(100));
                return new PackageDeploymentOutcome(true, 0, null, waited.Outcome);

            default:
                WriteLog($"{operationName}: timed out after {DeploymentWaitOptions.Default.Timeout.TotalSeconds:0} s without completion.");
                try
                {
                    operation.Cancel();
                }
                catch (Exception)
                {
                }

                return new PackageDeploymentOutcome(false, HResultTimeout, null, waited.Outcome);
        }
    }

    private static PackageDeploymentOutcome ReadOutcome(
        IAsyncOperationWithProgress<DeploymentResult, DeploymentProgress> operation,
        AsyncStatus status)
    {
        if (status == AsyncStatus.Canceled)
        {
            return new PackageDeploymentOutcome(false, HResultCancelled, null, DeploymentWaitOutcome.Completed);
        }

        // On failure PackageManager still exposes a DeploymentResult whose ErrorText carries the
        // specific reason; the exception surfaced by the async error is only a generic message.
        DeploymentResult? result = null;
        try
        {
            result = operation.GetResults();
        }
        catch (Exception)
        {
        }

        var extendedError = TryGet(() => result?.ExtendedErrorCode);
        var hresult = extendedError?.HResult ?? 0;
        if (status == AsyncStatus.Completed && hresult == 0)
        {
            return new PackageDeploymentOutcome(true, 0, null, DeploymentWaitOutcome.Completed);
        }

        var asyncError = TryGet(() => operation.ErrorCode);
        if (hresult == 0)
        {
            hresult = asyncError?.HResult is int code and not 0 ? code : HResultFail;
        }

        var errorText = TryGet(() => result?.ErrorText);
        if (string.IsNullOrWhiteSpace(errorText))
        {
            errorText = extendedError?.Message ?? asyncError?.Message;
        }

        return new PackageDeploymentOutcome(false, hresult, errorText, DeploymentWaitOutcome.Completed);
    }

    private static T? TryGet<T>(Func<T?> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteLog(string message) =>
        AppLogStore.WriteLog(LogFileName, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {message}{Environment.NewLine}");
}
