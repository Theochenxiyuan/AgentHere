using System.Globalization;
using AgentHere.Core.Config;
using AgentHere.Core.History;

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
    private const string SingleTurnHeaderPrefix = "[Previous turn attached for follow-up — Source: ";
    private const string SingleTurnPromptHeading = "Previous prompt:\n";
    private const string SingleTurnOutputSeparator = "\n\nPrevious output:\n";
    private const string SingleTurnOutputOnlyPrefix = "\nPrevious output:\n";
    private const string MultiTurnHeaderPrefix = "[Previous conversation attached for follow-up (";
    private const string MultiTurnHeaderSuffix = " turns)]";
    private const string FirstTurnHeadingPrefix = "--- Turn 1 (";

    private static readonly string[] InteractiveHintKeywords =
    [
        "authentication required",
        "auth required",
        "please visit",
        "log in",
        "not logged in",
        "not signed in",
        "sign in",
        "permission required",
        "not trusted",
        "untrusted workspace",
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

    /// <summary>
    /// Picks what a finished run keeps with its history entry: the stdout of a completed or stopped run, never stderr
    /// or the output of a failed run. Returns null when there is nothing to keep.
    /// </summary>
    public static PromptHistoryOutputCapture? ResolveHistoryOutput(
        InlineRunStage stage,
        string? stdout,
        bool stdoutTruncated,
        TimeSpan elapsed)
    {
        if (stage is not (InlineRunStage.Completed or InlineRunStage.Stopped))
        {
            return null;
        }

        var text = (stdout ?? string.Empty).TrimEnd();
        if (text.Trim().Length == 0)
        {
            return null;
        }

        var info = new PromptHistoryOutput
        {
            Partial = stage == InlineRunStage.Stopped,
            Truncated = stdoutTruncated,
            ElapsedMilliseconds = elapsed < TimeSpan.Zero ? 0 : (long)elapsed.TotalMilliseconds,
        };
        return new PromptHistoryOutputCapture(info, text);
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
    /// follow-up text capsule. When the payload carries a single prior follow-up capsule
    /// (inline or saved via <see cref="PastedTextStore"/>), flattens it into a numbered
    /// multi-turn transcript instead of nesting fenced blocks.
    /// </summary>
    public static string FormatFollowUpCapsuleText(
        string sourceLabel,
        string? modelLabel,
        InvocationPayload payload,
        IReadOnlyList<PromptTemplate>? templates,
        string outputText,
        bool isPartial = false,
        Func<string, string?>? tryReadText = null)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (TryExtractSinglePriorConversation(
                payload,
                tryReadText,
                out var prior,
                out var remainingSelectedPaths,
                out var remainingPastedTexts))
        {
            var currentPrompt = PromptComposer.Compose(
                payload.Cwd,
                remainingSelectedPaths,
                payload.Prompt ?? string.Empty,
                templates,
                payload.SelectedText,
                remainingPastedTexts,
                additionalInstructions: null);

            var nextTurnNumber = prior.TurnCount + 1;
            var currentTurnBlock = FormatTurnBlock(
                nextTurnNumber,
                FormatFollowUpSource(sourceLabel, modelLabel, isPartial),
                currentPrompt,
                outputText);

            return string.Create(
                CultureInfo.InvariantCulture,
                $"{MultiTurnHeaderPrefix}{nextTurnNumber}{MultiTurnHeaderSuffix}\n\n{prior.TurnsBody}\n\n{currentTurnBlock}");
        }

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
        var normalizedOutput = NormalizeLineEndings(outputText).TrimEnd();
        var sourceSummary = FormatFollowUpSource(sourceLabel, modelLabel, isPartial);

        var lines = new List<string>(6)
        {
            $"{SingleTurnHeaderPrefix}{sourceSummary}]",
        };

        var trimmedPrompt = NormalizeLineEndings(previousPrompt).Trim();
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

    private readonly record struct PriorFollowUpConversation(int TurnCount, string TurnsBody);

    private static string FormatFollowUpSource(string sourceLabel, string? modelLabel, bool isPartial)
    {
        var cleanSource = string.IsNullOrWhiteSpace(sourceLabel) ? "CLI" : sourceLabel.Trim();
        var baseSource = string.IsNullOrWhiteSpace(modelLabel)
            ? cleanSource
            : $"{cleanSource}, {modelLabel.Trim()}";
        return isPartial
            ? $"{baseSource}; partial, stopped early"
            : baseSource;
    }

    private static string FormatTurnBlock(int turnNumber, string sourceSummary, string? prompt, string output)
    {
        var lines = new List<string>(6)
        {
            string.Create(CultureInfo.InvariantCulture, $"--- Turn {turnNumber} ({sourceSummary}) ---"),
        };

        var trimmedPrompt = NormalizeLineEndings(prompt).Trim();
        if (trimmedPrompt.Length > 0)
        {
            lines.Add("Prompt:");
            lines.Add(trimmedPrompt);
            lines.Add(string.Empty);
        }

        lines.Add("Output:");
        lines.Add(NormalizeLineEndings(output).TrimEnd());
        return string.Join("\n", lines);
    }

    private static bool TryExtractSinglePriorConversation(
        InvocationPayload payload,
        Func<string, string?>? tryReadText,
        out PriorFollowUpConversation prior,
        out IReadOnlyList<string> remainingSelectedPaths,
        out IReadOnlyList<PastedTextSnippet>? remainingPastedTexts)
    {
        var selectedPaths = payload.SelectedPaths ?? [];
        var pastedTexts = payload.PastedTexts;
        prior = default;
        remainingSelectedPaths = selectedPaths;
        remainingPastedTexts = pastedTexts;

        var matchedPastedIndex = -1;
        var matchedPathIndex = -1;
        var matchCount = 0;
        var matchedPrior = default(PriorFollowUpConversation);

        if (pastedTexts is { Count: > 0 })
        {
            for (var i = 0; i < pastedTexts.Count; i++)
            {
                var snippet = pastedTexts[i];
                if (!string.IsNullOrWhiteSpace(snippet.Text) &&
                    TryParsePriorFollowUp(snippet.Text, out var parsed))
                {
                    matchCount++;
                    if (matchCount > 1)
                    {
                        return false;
                    }

                    matchedPastedIndex = i;
                    matchedPrior = parsed;
                }
            }
        }

        if (tryReadText is not null && selectedPaths.Count > 0)
        {
            for (var i = 0; i < selectedPaths.Count; i++)
            {
                var path = selectedPaths[i];
                if (PastedTextStore.IsPastedTextFile(path) &&
                    tryReadText(path) is { } fileText &&
                    TryParsePriorFollowUp(fileText, out var parsed))
                {
                    matchCount++;
                    if (matchCount > 1)
                    {
                        return false;
                    }

                    matchedPathIndex = i;
                    matchedPrior = parsed;
                }
            }
        }

        if (matchCount != 1)
        {
            return false;
        }

        prior = matchedPrior;
        if (matchedPathIndex >= 0)
        {
            remainingSelectedPaths = RemoveAt(selectedPaths, matchedPathIndex);
        }

        if (matchedPastedIndex >= 0 && pastedTexts is not null)
        {
            remainingPastedTexts = RemoveAt(pastedTexts, matchedPastedIndex);
        }

        return true;
    }

    private static bool TryParsePriorFollowUp(string text, out PriorFollowUpConversation prior)
    {
        prior = default;
        var normalized = NormalizeLineEndings(text);
        var firstNewline = normalized.IndexOf('\n');
        if (firstNewline <= 0)
        {
            return false;
        }

        var firstLine = normalized[..firstNewline];
        var body = normalized[(firstNewline + 1)..];

        if (firstLine.StartsWith(SingleTurnHeaderPrefix, StringComparison.Ordinal) &&
            firstLine.EndsWith(']'))
        {
            var source = firstLine[SingleTurnHeaderPrefix.Length..^1].Trim();
            if (source.Length == 0)
            {
                return false;
            }

            if (body.StartsWith(SingleTurnPromptHeading, StringComparison.Ordinal))
            {
                var afterPromptHeading = body[SingleTurnPromptHeading.Length..];
                var separatorIndex = afterPromptHeading.IndexOf(SingleTurnOutputSeparator, StringComparison.Ordinal);
                if (separatorIndex < 0)
                {
                    return false;
                }

                var turnPrompt = afterPromptHeading[..separatorIndex];
                var turnOutput = afterPromptHeading[(separatorIndex + SingleTurnOutputSeparator.Length)..];
                prior = new PriorFollowUpConversation(1, FormatTurnBlock(1, source, turnPrompt, turnOutput));
                return true;
            }

            if (body.StartsWith(SingleTurnOutputOnlyPrefix, StringComparison.Ordinal))
            {
                var turnOutput = body[SingleTurnOutputOnlyPrefix.Length..];
                prior = new PriorFollowUpConversation(1, FormatTurnBlock(1, source, prompt: null, turnOutput));
                return true;
            }

            return false;
        }

        if (firstLine.StartsWith(MultiTurnHeaderPrefix, StringComparison.Ordinal) &&
            firstLine.EndsWith(MultiTurnHeaderSuffix, StringComparison.Ordinal))
        {
            var countSpan = firstLine.AsSpan(
                MultiTurnHeaderPrefix.Length,
                firstLine.Length - MultiTurnHeaderPrefix.Length - MultiTurnHeaderSuffix.Length);
            if (!int.TryParse(countSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var turnCount) ||
                turnCount < 2)
            {
                return false;
            }

            if (!body.StartsWith("\n" + FirstTurnHeadingPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            prior = new PriorFollowUpConversation(turnCount, body[1..].TrimEnd());
            return true;
        }

        return false;
    }

    private static string NormalizeLineEndings(string? text) =>
        (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

    private static T[] RemoveAt<T>(IReadOnlyList<T> source, int indexToRemove)
    {
        var result = new T[source.Count - 1];
        for (var i = 0; i < indexToRemove; i++)
        {
            result[i] = source[i];
        }

        for (var i = indexToRemove + 1; i < source.Count; i++)
        {
            result[i - 1] = source[i];
        }

        return result;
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
