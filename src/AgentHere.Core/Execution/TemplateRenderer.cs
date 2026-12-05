using AgentHere.Core.Activation;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public sealed record TemplateRenderResult(
    bool Matched,
    string RenderedText,
    bool IncludedFilesPlaceholder);

public static class TemplateRenderer
{
    public static TemplateRenderResult TryRender(
        string rawPrompt,
        string cwd,
        IReadOnlyList<string> selectedPaths,
        IReadOnlyList<PromptTemplate> templates)
    {
        if (string.IsNullOrWhiteSpace(rawPrompt) || templates.Count == 0)
        {
            return new TemplateRenderResult(false, rawPrompt, false);
        }

        var trimmedStart = rawPrompt.TrimStart();
        if (!trimmedStart.StartsWith('/'))
        {
            return new TemplateRenderResult(false, rawPrompt, false);
        }

        var separatorIndex = -1;
        for (var i = 0; i < trimmedStart.Length; i++)
        {
            if (char.IsWhiteSpace(trimmedStart[i]))
            {
                separatorIndex = i;
                break;
            }
        }

        var token = separatorIndex < 0 ? trimmedStart : trimmedStart[..separatorIndex];
        var remainder = separatorIndex < 0 ? string.Empty : trimmedStart[separatorIndex..].Trim();

        var template = templates.FirstOrDefault(t =>
            string.Equals(t.Trigger, token, StringComparison.OrdinalIgnoreCase));
        if (template is null)
        {
            return new TemplateRenderResult(false, rawPrompt, false);
        }

        var filesText = FormatFilesBlock(cwd, selectedPaths);
        var includedFiles = template.Template.Contains("{{files}}", StringComparison.Ordinal);

        var rendered = template.Template
            .Replace("{{cwd}}", cwd, StringComparison.Ordinal)
            .Replace("{{files}}", filesText, StringComparison.Ordinal)
            .Replace("{{input}}", remainder, StringComparison.Ordinal);

        // Collapse excessive blank lines when optional placeholders ({{files}} or {{input}}) are empty
        rendered = NormalizeBlankLines(rendered);
        return new TemplateRenderResult(true, rendered, includedFiles);
    }

    public static string FormatFilesBlock(string cwd, IReadOnlyList<string> selectedPaths)
    {
        if (selectedPaths.Count == 0)
        {
            return string.Empty;
        }

        var lines = selectedPaths
            .Select(path => ImageFileTypes.IsImagePath(path)
                ? $"- {ImageFileTypes.ToAbsolutePath(cwd, path)}"
                : $"- {ContextSelectionNormalizer.ToContextDisplayPath(cwd, path)}");
        return string.Join("\n", lines);
    }

    private static string NormalizeBlankLines(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        while (normalized.Contains("\n\n\n", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        }

        return normalized.Trim();
    }
}
