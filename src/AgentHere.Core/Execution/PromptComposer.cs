using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public static class PromptComposer
{
    public static string Compose(
        string cwd,
        IReadOnlyList<string> selectedPaths,
        string rawPrompt,
        IReadOnlyList<PromptTemplate>? templates = null,
        string? selectedText = null)
    {
        var templateResult = templates is { Count: > 0 }
            ? TemplateRenderer.TryRender(rawPrompt, cwd, selectedPaths, templates)
            : new TemplateRenderResult(false, rawPrompt, false);

        var body = (templateResult.Matched ? templateResult.RenderedText : rawPrompt ?? string.Empty).Trim();
        var segments = new List<string>(4);

        if (selectedPaths.Count > 0 && !(templateResult.Matched && templateResult.IncludedFilesPlaceholder))
        {
            var imagePaths = selectedPaths.Where(ImageFileTypes.IsImagePath).ToArray();
            var otherPaths = selectedPaths.Where(path => !ImageFileTypes.IsImagePath(path)).ToArray();

            if (otherPaths.Length > 0)
            {
                var filesBlock = TemplateRenderer.FormatFilesBlock(cwd, otherPaths);
                segments.Add($"Selected paths (relative to current directory):\n{filesBlock}");
            }

            if (imagePaths.Length > 0)
            {
                var imagesBlock = string.Join("\n", imagePaths.Select(path => $"- {ImageFileTypes.ToAbsolutePath(cwd, path)}"));
                segments.Add($"Attached images (open and view each file):\n{imagesBlock}");
            }
        }

        if (!string.IsNullOrWhiteSpace(selectedText))
        {
            var normalizedText = selectedText
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .TrimEnd('\n');
            var fence = BuildSafeMarkdownFence(normalizedText);
            segments.Add($"Selected text:\n{fence}\n{normalizedText}\n{fence}");
        }

        if (!string.IsNullOrEmpty(body))
        {
            segments.Add(body);
        }

        return segments.Count == 0
            ? string.Empty
            : string.Join("\n\n", segments);
    }

    private static string BuildSafeMarkdownFence(string content)
    {
        var maxRun = 0;
        var currentRun = 0;
        foreach (var ch in content)
        {
            if (ch == '`')
            {
                currentRun++;
                if (currentRun > maxRun)
                {
                    maxRun = currentRun;
                }
            }
            else
            {
                currentRun = 0;
            }
        }

        return new string('`', Math.Max(3, maxRun + 1));
    }
}
