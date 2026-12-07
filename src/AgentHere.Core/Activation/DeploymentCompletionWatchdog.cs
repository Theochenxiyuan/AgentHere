using System.Diagnostics;

namespace AgentHere.Core.Activation;

public enum DeploymentWaitOutcome
{
    Completed = 0,
    AppliedWithoutCompletion = 1,
    TimedOut = 2,
}

public sealed record DeploymentWaitOptions(
    TimeSpan PollInterval,
    TimeSpan AppliedGracePeriod,
    TimeSpan Timeout)
{
    public static DeploymentWaitOptions Default { get; } = new(
        PollInterval: TimeSpan.FromMilliseconds(500),
        AppliedGracePeriod: TimeSpan.FromSeconds(3),
        Timeout: TimeSpan.FromSeconds(30));
}

public sealed record DeploymentWaitResult<T>(DeploymentWaitOutcome Outcome, T? Result);

/// <summary>
/// Waits for a package deployment while independently polling the system state, because the
/// deployment completion callback is occasionally never delivered even though Windows reports success.
/// </summary>
public static class DeploymentCompletionWatchdog
{
    public static async Task<DeploymentWaitResult<T>> WaitAsync<T>(
        Task<T> completion,
        Func<bool> isApplied,
        DeploymentWaitOptions options)
    {
        ArgumentNullException.ThrowIfNull(completion);
        ArgumentNullException.ThrowIfNull(isApplied);
        ArgumentNullException.ThrowIfNull(options);

        var stopwatch = Stopwatch.StartNew();
        TimeSpan? appliedAt = null;
        while (true)
        {
            var delay = Task.Delay(options.PollInterval);
            if (await Task.WhenAny(completion, delay).ConfigureAwait(false) == completion)
            {
                return new DeploymentWaitResult<T>(
                    DeploymentWaitOutcome.Completed,
                    await completion.ConfigureAwait(false));
            }

            var elapsed = stopwatch.Elapsed;
            if (appliedAt is null)
            {
                if (SafeIsApplied(isApplied))
                {
                    appliedAt = elapsed;
                }
            }
            else if (elapsed - appliedAt.Value >= options.AppliedGracePeriod)
            {
                return new DeploymentWaitResult<T>(DeploymentWaitOutcome.AppliedWithoutCompletion, default);
            }

            if (elapsed >= options.Timeout)
            {
                return new DeploymentWaitResult<T>(
                    appliedAt is not null
                        ? DeploymentWaitOutcome.AppliedWithoutCompletion
                        : DeploymentWaitOutcome.TimedOut,
                    default);
            }
        }
    }

    private static bool SafeIsApplied(Func<bool> isApplied)
    {
        try
        {
            return isApplied();
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public static class DeploymentErrorFormatter
{
    public static string Describe(int hresult, string? errorText)
    {
        var code = $"0x{unchecked((uint)hresult):X8}";
        var text = errorText?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return code;
        }

        return text.Contains(code, StringComparison.OrdinalIgnoreCase)
            ? text
            : $"{text} ({code})";
    }
}
