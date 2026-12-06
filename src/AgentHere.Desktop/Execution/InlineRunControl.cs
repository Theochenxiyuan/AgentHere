namespace AgentHere.Desktop.Execution;

/// <summary>Stops one inline run, and remembers whether it was stopped because the task moved to a terminal.</summary>
internal sealed class InlineRunControl : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private bool _disposed;

    public CancellationToken Token => _cancellation.Token;

    public bool IsHandedOffToTerminal { get; private set; }

    public void Stop()
    {
        if (!_disposed)
        {
            _cancellation.Cancel();
        }
    }

    public void HandOffToTerminal()
    {
        IsHandedOffToTerminal = true;
        Stop();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancellation.Dispose();
    }
}
