namespace AgentHere.Core.Execution;

/// <summary>A long text paste kept out of the prompt box; <see cref="Number"/> matches the launcher capsule label.</summary>
public sealed record PastedTextSnippet(int Number, string Text);

/// <summary>Decides when pasted text collapses into a capsule and when it is too long to inline in the prompt.</summary>
public static class PastedTextPolicy
{
    public const int CollapseLineThreshold = 10;
    public const int CollapseLengthThreshold = 800;

    /// <summary>Longer snippets are sent as a file so the composed prompt stays within command-line limits.</summary>
    public const int MaxInlineLength = SelectionCapturePolicy.MaxSelectedTextLength;

    public static string Normalize(string? text) =>
        (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

    public static bool ShouldCollapse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = Normalize(text);
        return normalized.Length > CollapseLengthThreshold || CountLines(normalized) > CollapseLineThreshold;
    }

    public static int CountLines(string? text)
    {
        var basis = Normalize(text).TrimEnd('\n');
        return string.IsNullOrEmpty(basis) ? 1 : basis.Count(ch => ch == '\n') + 1;
    }

    public static bool RequiresFile(string? text) => Normalize(text).Length > MaxInlineLength;

    public static string BuildPreview(string? text) => SelectionCapturePolicy.BuildPreview(Normalize(text));
}
