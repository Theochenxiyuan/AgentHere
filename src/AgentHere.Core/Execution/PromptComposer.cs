using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public static class PromptComposer
{
    public static string Compose(
        string cwd,
        IReadOnlyList<string> selectedPaths,
        string rawPrompt,
        IReadOnlyList<PromptTemplate>? templates = null,
        string? selectedText = null,
        IReadOnlyList<PastedTextSnippet>? pastedTexts = null,
        string? additionalInstructions = null)
    {
        var templateResult = templates is { Count: > 0 }
            ? TemplateRenderer.TryRender(rawPrompt, cwd, selectedPaths, templates)
            : new TemplateRenderResult(false, rawPrompt, false);

        var body = (templateResult.Matched ? templateResult.RenderedText : rawPrompt ?? string.Empty).Trim();
        var segments = new List<string>(6);
        string[] pastedTextFiles = [];

        if (selectedPaths.Count > 0 && !(templateResult.Matched && templateResult.IncludedFilesPlaceholder))
        {
            var imagePaths = selectedPaths.Where(ImageFileTypes.IsImagePath).ToArray();
            pastedTextFiles = selectedPaths.Where(PastedTextStore.IsPastedTextFile).ToArray();
            var otherPaths = selectedPaths
                .Where(path => !ImageFileTypes.IsImagePath(path) && !PastedTextStore.IsPastedTextFile(path))
                .ToArray();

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
            segments.Add(FormatFencedBlock("Selected text:", selectedText));
        }

        if (pastedTexts is { Count: > 0 })
        {
            foreach (var snippet in pastedTexts.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Number))
            {
                segments.Add(FormatFencedBlock($"Pasted text {snippet.Number}:", snippet.Text));
            }
        }

        if (pastedTextFiles.Length > 0)
        {
            var textFilesBlock = string.Join("\n", pastedTextFiles.Select(path => $"- {ImageFileTypes.ToAbsolutePath(cwd, path)}"));
            segments.Add($"Pasted text files (read each file in full):\n{textFilesBlock}");
        }

        if (!string.IsNullOrEmpty(body))
        {
            segments.Add(body);
        }

        if (segments.Count > 0 && !string.IsNullOrWhiteSpace(additionalInstructions))
        {
            segments.Add($"Additional instructions:\n{additionalInstructions.Trim()}");
        }

        return segments.Count == 0
            ? string.Empty
            : string.Join("\n\n", segments);
    }

    private static string FormatFencedBlock(string heading, string content)
    {
        var normalizedText = content
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd('\n');
        var fence = BuildSafeMarkdownFence(normalizedText);
        return $"{heading}\n{fence}\n{normalizedText}\n{fence}";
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
