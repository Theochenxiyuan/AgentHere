using AgentHere.Core.Config;

namespace AgentHere.Core.Activation;

/// <summary>
/// What a command-line launch fills into the launcher. It never sends anything by itself.
/// <see cref="MissingPathCount"/> / <see cref="FirstMissingPath"/> report paths that were given but not found.
/// </summary>
public sealed record LaunchPrefill(
    string? Prompt = null,
    string? Target = null,
    string? Template = null,
    int MissingPathCount = 0,
    string? FirstMissingPath = null)
{
    public const int MaxPromptLength = 32_768;
    public const int MaxNameLength = 256;
    public const int MaxMissingPathLength = 2_048;

    public bool IsEmpty =>
        Prompt is null && Target is null && Template is null && MissingPathCount == 0;
}

public static class LaunchPrefillMatcher
{
    /// <summary>Matches an enabled Agent by id first, then by display name (both case-insensitive).</summary>
    public static TargetProfile? FindTarget(IReadOnlyList<TargetProfile> targets, string? target)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var name = target?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        return targets.FirstOrDefault(t => string.Equals(t.Id, name, StringComparison.OrdinalIgnoreCase))
            ?? targets.FirstOrDefault(t => string.Equals(t.DisplayName.Trim(), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Matches a template trigger with or without its leading "/" (case-insensitive).</summary>
    public static PromptTemplate? FindTemplate(IReadOnlyList<PromptTemplate> templates, string? template)
    {
        ArgumentNullException.ThrowIfNull(templates);
        var trigger = NormalizeTrigger(template);
        return trigger is null
            ? null
            : templates.FirstOrDefault(t => string.Equals(t.Trigger, trigger, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Builds the prompt box text: "/trigger prompt", "/trigger " (ready for input), or the prompt alone.</summary>
    public static string ComposePromptText(PromptTemplate? template, string? prompt)
    {
        if (template is null)
        {
            return prompt ?? string.Empty;
        }

        return string.IsNullOrEmpty(prompt)
            ? template.Trigger + " "
            : template.Trigger + " " + prompt;
    }

    private static string? NormalizeTrigger(string? template)
    {
        var trimmed = template?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        trimmed = trimmed.TrimStart('/');
        return trimmed.Length == 0 ? null : "/" + trimmed;
    }
}
