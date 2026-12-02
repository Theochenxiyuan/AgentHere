using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public static class PromptComposer
{
    public static string Compose(
        string cwd,
        IReadOnlyList<string> selectedPaths,
        string rawPrompt,
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        var templateResult = templates is { Count: > 0 }
            ? TemplateRenderer.TryRender(rawPrompt, cwd, selectedPaths, templates)
            : new TemplateRenderResult(false, rawPrompt, false);

        var body = (templateResult.Matched ? templateResult.RenderedText : rawPrompt ?? string.Empty).Trim();

        if (selectedPaths.Count == 0)
        {
            return body;
        }

        if (templateResult.Matched && templateResult.IncludedFilesPlaceholder)
        {
            return body;
        }

        var filesBlock = TemplateRenderer.FormatFilesBlock(cwd, selectedPaths);
        var contextHeader = $"Selected paths (relative to current directory):\n{filesBlock}";

        return string.IsNullOrEmpty(body)
            ? contextHeader
            : $"{contextHeader}\n\n{body}";
    }
}
