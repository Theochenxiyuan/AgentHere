using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.Execution;

/// <summary>Progress of a running inline one-shot task, reported on the caller's synchronization context.</summary>
internal sealed record InlinePrintSnapshot(
    string Stdout,
    bool HasStdout,
    bool StdoutTruncated,
    string? LatestStderrLine,
    bool InteractiveHintDetected,
    bool FirstOutputTimedOut);

internal sealed record InlinePrintResult(
    int? ExitCode,
    TimeSpan Elapsed,
    string Stdout,
    bool StdoutTruncated,
    string Stderr,
    bool StderrTruncated,
    bool Cancelled);

/// <summary>
/// Runs a one-shot CLI command without a terminal window and captures its cleaned stdout / stderr.
/// </summary>
internal sealed class InlinePrintRunner
{
    private const int ReadBufferSize = 4096;
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(80);
    private static readonly TimeSpan StreamDrainTimeout = TimeSpan.FromSeconds(2);

    public async Task<InlinePrintResult> RunAsync(
        ExecutionPayload payload,
        IProgress<InlinePrintSnapshot>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = CreateStartInfo(payload);
        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Unable to start '{payload.FileName}'.");
            }
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException($"{payload.FileName}: {exception.Message}", exception);
        }

        // Non-TTY CLIs such as `codex exec` keep waiting for extra stdin input until they see EOF.
        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
        }

        var gate = new object();
        var stdout = new AnsiTextStripper(InlineOutputPolicy.MaxCaptureLength);
        var stderr = new AnsiTextStripper(InlineOutputPolicy.MaxCaptureLength);
        var changeVersion = 0;
        void OnChanged() => Interlocked.Increment(ref changeVersion);

        using var cancelRegistration = cancellationToken.Register(() => TryKillProcessTree(process));
        var stdoutPump = PumpAsync(process.StandardOutput, stdout, gate, OnChanged);
        var stderrPump = PumpAsync(process.StandardError, stderr, gate, OnChanged);

        using var reportStop = new CancellationTokenSource();
        var reporter = progress is null
            ? Task.CompletedTask
            : ReportLoopAsync(stdout, stderr, gate, () => Volatile.Read(ref changeVersion), stopwatch, progress, reportStop.Token);

        try
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

            // A detached grandchild can keep the pipes open after the CLI exits; do not wait on it forever.
            var pumps = Task.WhenAll(stdoutPump, stderrPump);
            await Task.WhenAny(pumps, Task.Delay(StreamDrainTimeout, CancellationToken.None)).ConfigureAwait(false);
        }
        finally
        {
            reportStop.Cancel();
            await reporter.ConfigureAwait(false);
        }

        stopwatch.Stop();
        int? exitCode;
        try
        {
            exitCode = process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            exitCode = null;
        }

        lock (gate)
        {
            return new InlinePrintResult(
                ExitCode: exitCode,
                Elapsed: stopwatch.Elapsed,
                Stdout: stdout.Text,
                StdoutTruncated: stdout.IsTruncated,
                Stderr: stderr.Text,
                StderrTruncated: stderr.IsTruncated,
                Cancelled: cancellationToken.IsCancellationRequested);
        }
    }

    private static ProcessStartInfo CreateStartInfo(ExecutionPayload payload)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = payload.FileName,
            WorkingDirectory = Directory.Exists(payload.Cwd)
                ? payload.Cwd
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.Environment["NO_COLOR"] = "1";

        foreach (var argument in payload.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static async Task PumpAsync(StreamReader reader, AnsiTextStripper sink, object gate, Action onChanged)
    {
        var buffer = new char[ReadBufferSize];
        while (true)
        {
            int read;
            try
            {
                read = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            if (read == 0)
            {
                return;
            }

            lock (gate)
            {
                sink.Append(buffer.AsSpan(0, read));
            }

            onChanged();
        }
    }

    private static async Task ReportLoopAsync(
        AnsiTextStripper stdout,
        AnsiTextStripper stderr,
        object gate,
        Func<int> getVersion,
        Stopwatch stopwatch,
        IProgress<InlinePrintSnapshot> progress,
        CancellationToken stopToken)
    {
        var reportedVersion = -1;
        var interactiveHint = false;
        var timedOut = false;
        while (!stopToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(ReportInterval, stopToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var version = getVersion();
            InlinePrintSnapshot snapshot;
            lock (gate)
            {
                var hasStdout = stdout.HasVisibleText();
                var timedOutNow = InlineOutputPolicy.HasFirstOutputTimedOut(stopwatch.Elapsed, hasStdout);
                if (version == reportedVersion && timedOutNow == timedOut)
                {
                    continue;
                }

                var stderrTail = stderr.GetTail(InlineOutputPolicy.StderrSummaryMaxLength * 32);
                interactiveHint |= !hasStdout && InlineOutputPolicy.ContainsInteractiveHint(stderrTail);
                timedOut = timedOutNow;
                snapshot = new InlinePrintSnapshot(
                    Stdout: hasStdout ? stdout.Text : string.Empty,
                    HasStdout: hasStdout,
                    StdoutTruncated: stdout.IsTruncated,
                    LatestStderrLine: InlineOutputPolicy.SummarizeStderrLine(InlineOutputPolicy.GetLastNonEmptyLine(stderrTail)),
                    InteractiveHintDetected: interactiveHint,
                    FirstOutputTimedOut: timedOut);
            }

            reportedVersion = version;
            progress.Report(snapshot);
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException or AggregateException)
        {
            // The process already exited or is exiting; nothing is left to stop.
        }
    }
}
