using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class DeploymentCompletionWatchdogTests
{
    private static readonly DeploymentWaitOptions FastOptions = new(
        PollInterval: TimeSpan.FromMilliseconds(10),
        AppliedGracePeriod: TimeSpan.FromMilliseconds(60),
        Timeout: TimeSpan.FromMilliseconds(400));

    [Fact]
    public async Task WaitAsync_ReturnsResultWhenOperationCompletes()
    {
        var result = await DeploymentCompletionWatchdog.WaitAsync(
            Task.FromResult(42),
            isApplied: () => false,
            FastOptions);

        Assert.Equal(DeploymentWaitOutcome.Completed, result.Outcome);
        Assert.Equal(42, result.Result);
    }

    [Fact]
    public async Task WaitAsync_PrefersCompletionArrivingWithinGracePeriod()
    {
        var completion = new TaskCompletionSource<int>();
        var polls = 0;

        var result = await DeploymentCompletionWatchdog.WaitAsync(
            completion.Task,
            isApplied: () =>
            {
                if (Interlocked.Increment(ref polls) == 1)
                {
                    _ = Task.Delay(15).ContinueWith(_ => completion.TrySetResult(7), TaskScheduler.Default);
                }

                return true;
            },
            FastOptions with { AppliedGracePeriod = TimeSpan.FromSeconds(5), Timeout = TimeSpan.FromSeconds(10) });

        Assert.Equal(DeploymentWaitOutcome.Completed, result.Outcome);
        Assert.Equal(7, result.Result);
    }

    [Fact]
    public async Task WaitAsync_ReportsAppliedWhenCompletionNeverArrives()
    {
        var completion = new TaskCompletionSource<int>();
        var applied = false;
        _ = Task.Delay(30).ContinueWith(_ => Volatile.Write(ref applied, true), TaskScheduler.Default);

        var result = await DeploymentCompletionWatchdog.WaitAsync(
            completion.Task,
            isApplied: () => Volatile.Read(ref applied),
            FastOptions with { Timeout = TimeSpan.FromSeconds(10) });

        Assert.Equal(DeploymentWaitOutcome.AppliedWithoutCompletion, result.Outcome);
    }

    [Fact]
    public async Task WaitAsync_TimesOutWhenNothingHappens()
    {
        var completion = new TaskCompletionSource<int>();

        var result = await DeploymentCompletionWatchdog.WaitAsync(
            completion.Task,
            isApplied: () => false,
            FastOptions);

        Assert.Equal(DeploymentWaitOutcome.TimedOut, result.Outcome);
    }

    [Fact]
    public async Task WaitAsync_TreatsThrowingProbeAsNotApplied()
    {
        var completion = new TaskCompletionSource<int>();

        var result = await DeploymentCompletionWatchdog.WaitAsync(
            completion.Task,
            isApplied: () => throw new InvalidOperationException("probe failed"),
            FastOptions);

        Assert.Equal(DeploymentWaitOutcome.TimedOut, result.Outcome);
    }

    [Theory]
    [InlineData(unchecked((int)0x80073CF9), null, "0x80073CF9")]
    [InlineData(unchecked((int)0x80073CF9), "  ", "0x80073CF9")]
    [InlineData(unchecked((int)0x80070057), "The parameter is incorrect.", "The parameter is incorrect. (0x80070057)")]
    [InlineData(unchecked((int)0x80073CF9), "Install failed (Exception from HRESULT: 0x80073CF9)", "Install failed (Exception from HRESULT: 0x80073CF9)")]
    public void DescribeDeploymentError_AlwaysIncludesErrorCode(int hresult, string? text, string expected)
    {
        Assert.Equal(expected, DeploymentErrorFormatter.Describe(hresult, text));
    }
}
