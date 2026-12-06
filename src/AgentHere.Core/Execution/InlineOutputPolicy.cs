using System.Globalization;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public enum InlineRunStage
{
    Waiting = 0,
    Streaming = 1,
    Stopped = 2,
    Completed = 3,
    Failed = 4,
}

/// <summary>Routing and output rules for running one-shot CLI modes with their output shown in the launcher.</summary>
public static class InlineOutputPolicy
{
    public const int MaxCaptureLength = 1024 * 1024;
    public const int StderrSummaryMaxLength = 160;
    public static readonly TimeSpan FirstOutputTimeout = TimeSpan.FromSeconds(15);

    private const int HintScanLength = 4096;

    private static readonly string[] InteractiveHintKeywords =
    [
        "authentication required",
        "auth required",
        "please visit",
        "log in",
        "sign in",
        "not trusted",
        "do you trust",
        "approve",
        "press enter",
        "[y/n]",
        "(y/n)",
    ];

    /// <summary>
    /// True when a submission should run without a terminal and show its output in the launcher.
    /// <paramref name="requestedMode"/> is the mode before one-shot modes turn <see cref="LaunchMode.OpenAgent"/> into a send.
    /// </summary>
    public static bool ShouldRouteInline(
        bool inlineOutputEnabled,
        TargetProfile? target,
        string? launchModeId,
        LaunchMode requestedMode)
    {
        if (!inlineOutputEnabled ||
            requestedMode != LaunchMode.SendTask ||
            target is null ||
            !string.Equals(target.Transport, TargetTransports.TerminalCli, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var activeMode = target.ResolveLaunchMode(launchModeId);
        return activeMode?.HoldOnExit == true &&
               target.GetLaunchCapabilities(activeMode.Id).SupportsAutoSend;
    }

    /// <summary>True when the launcher's secondary button should become "Run in terminal" for the current selection.</summary>
    public static bool UsesTerminalRunSlot(bool inlineOutputEnabled, TargetProfile? target, string? launchModeId) =>
        target is not null &&
        ShouldRouteInline(inlineOutputEnabled, target, launchModeId, LaunchMode.SendTask) &&
        !target.GetLaunchCapabilities(target.ResolveLaunchMode(launchModeId)?.Id).SupportsOpenAgent;

    /// <summary>Detects stderr text asking for login, trust, approval, or other input that only a real terminal can give.</summary>
    public static bool ContainsInteractiveHint(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var scanned = text.Length > HintScanLength ? text[^HintScanLength..] : text;
        foreach (var keyword in InteractiveHintKeywords)
        {
            if (scanned.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return ContainsInteractiveWord(scanned);
    }

    public static string? GetLastNonEmptyLine(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var end = text.Length;
        while (end > 0)
        {
            var start = text.LastIndexOf('\n', end - 1);
            var line = text.AsSpan(start + 1, end - start - 1).Trim();
            if (!line.IsEmpty)
            {
                return line.ToString();
            }

            if (start < 0)
            {
                break;
            }

            end = start;
        }

        return null;
    }

    /// <summary>Collapses whitespace in one stderr line and shortens it for the single-line waiting summary.</summary>
    public static string? SummarizeStderrLine(string? line, int maxLength = StderrSummaryMaxLength)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var collapsed = string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (maxLength > 1 && collapsed.Length > maxLength)
        {
            collapsed = collapsed[..(maxLength - 1)].TrimEnd() + "…";
        }

        return collapsed;
    }

    public static InlineRunStage ResolveFinalStage(int? exitCode, bool cancelled) =>
        cancelled
            ? InlineRunStage.Stopped
            : exitCode == 0 ? InlineRunStage.Completed : InlineRunStage.Failed;

    public static bool HasFirstOutputTimedOut(TimeSpan elapsed, bool hasStdout) =>
        !hasStdout && elapsed >= FirstOutputTimeout;

    /// <summary>
    /// Text shown in the output area once the run ends: stdout when there is any,
    /// otherwise stderr for failed runs and for runs that finished without stdout.
    /// </summary>
    public static string ResolveDisplayText(InlineRunStage stage, string? stdout, string? stderr)
    {
        var cleanStdout = (stdout ?? string.Empty).TrimEnd();
        if (cleanStdout.Trim().Length > 0)
        {
            return cleanStdout;
        }

        return stage is InlineRunStage.Failed or InlineRunStage.Completed
            ? (stderr ?? string.Empty).Trim()
            : string.Empty;
    }

    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        if (elapsed.TotalSeconds < 60)
        {
            return (Math.Floor(elapsed.TotalSeconds * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "s";
        }

        var totalSeconds = (long)Math.Floor(elapsed.TotalSeconds);
        return string.Create(CultureInfo.InvariantCulture, $"{totalSeconds / 60}m {totalSeconds % 60:00}s");
    }

    /// <summary>
    /// Composes the prior one-shot prompt (expanding slash templates and preserving attachments,
    /// without duplicating default instructions) together with its output into a self-contained
    /// follow-up text capsule.
    /// </summary>
    public static string FormatFollowUpCapsuleText(
        string sourceLabel,
        string? modelLabel,
        InvocationPayload payload,
        IReadOnlyList<PromptTemplate>? templates,
        string outputText,
        bool isPartial = false)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var composedPrompt = PromptComposer.Compose(
            payload.Cwd,
            payload.SelectedPaths ?? [],
            payload.Prompt ?? string.Empty,
            templates,
            payload.SelectedText,
            payload.PastedTexts,
            additionalInstructions: null);
        return FormatFollowUpCapsuleText(sourceLabel, modelLabel, composedPrompt, outputText, isPartial);
    }

    /// <summary>
    /// Wraps a previous inline prompt and output with structured source metadata so the next Agent
    /// clearly sees it is carried-over context from a prior one-shot run rather than raw user input.
    /// </summary>
    public static string FormatFollowUpCapsuleText(
        string sourceLabel,
        string? modelLabel,
        string? previousPrompt,
        string outputText,
        bool isPartial = false)
    {
        var normalizedOutput = (outputText ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd();

        var sourceParts = new List<string>(2);
        var cleanSource = string.IsNullOrWhiteSpace(sourceLabel) ? "CLI" : sourceLabel.Trim();
        sourceParts.Add(string.IsNullOrWhiteSpace(modelLabel)
            ? cleanSource
            : $"{cleanSource}, {modelLabel.Trim()}");
        if (isPartial)
        {
            sourceParts.Add("partial, stopped early");
        }

        var lines = new List<string>(6)
        {
            $"[Previous turn attached for follow-up — Source: {string.Join("; ", sourceParts)}]",
        };

        var trimmedPrompt = (previousPrompt ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
        if (trimmedPrompt.Length > 0)
        {
            lines.Add("Previous prompt:");
            lines.Add(trimmedPrompt);
        }

        lines.Add(string.Empty);
        lines.Add("Previous output:");
        lines.Add(normalizedOutput);
        return string.Join("\n", lines);
    }

    private static bool ContainsInteractiveWord(string text)
    {
        const string word = "interactive";
        var index = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        while (index >= 0)
        {
            var prefix = text.AsSpan(0, index);
            var negated = prefix.EndsWith("non-", StringComparison.OrdinalIgnoreCase) ||
                          prefix.EndsWith("non", StringComparison.OrdinalIgnoreCase) ||
                          prefix.EndsWith("non ", StringComparison.OrdinalIgnoreCase);
            if (!negated)
            {
                return true;
            }

            index = text.IndexOf(word, index + word.Length, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
