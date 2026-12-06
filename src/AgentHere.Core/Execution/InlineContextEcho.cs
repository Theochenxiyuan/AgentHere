using AgentHere.Core.Activation;

namespace AgentHere.Core.Execution;

public enum InlineContextKind
{
    SelectedText,
    File,
    Directory,
    Image,
    PastedText,
}

/// <summary>One attachment of a sent prompt, echoed read-only above the inline result.</summary>
public sealed record InlineContextItem(
    InlineContextKind Kind,
    string? FullPath,
    string DisplayPath,
    int Number = 0,
    int LineCount = 0,
    int CharCount = 0,
    string? PreviewText = null);

/// <summary>Rebuilds the launcher's capsule list from a sent payload so the result view labels match the compose area.</summary>
public static class InlineContextEcho
{
    public static IReadOnlyList<InlineContextItem> FromPayload(
        InvocationPayload payload,
        Func<string, bool> isDirectory,
        Func<string, string?> tryReadText)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(isDirectory);
        ArgumentNullException.ThrowIfNull(tryReadText);

        var items = new List<InlineContextItem>();
        if (SelectionCapturePolicy.NormalizeAndClamp(payload.SelectedText) is { } selected)
        {
            items.Add(new InlineContextItem(
                InlineContextKind.SelectedText,
                FullPath: null,
                DisplayPath: string.Empty,
                LineCount: selected.LineCount,
                CharCount: selected.ClampedLength,
                PreviewText: selected.PreviewText));
        }

        foreach (var path in payload.SelectedPaths ?? [])
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                items.Add(FromPath(payload.Cwd, path.Trim(), isDirectory, tryReadText));
            }
        }

        foreach (var snippet in payload.PastedTexts ?? [])
        {
            if (!string.IsNullOrWhiteSpace(snippet.Text))
            {
                items.Add(CreatePastedText(snippet.Number, snippet.Text, fullPath: null));
            }
        }

        return items;
    }

    private static InlineContextItem FromPath(
        string cwd,
        string path,
        Func<string, bool> isDirectory,
        Func<string, string?> tryReadText)
    {
        if (PastedImageStore.TryParseSequence(path, out var imageNumber))
        {
            return new InlineContextItem(InlineContextKind.Image, path, path, Number: imageNumber);
        }

        if (PastedTextStore.TryParseSequence(path, out var textNumber) && tryReadText(path) is { } text)
        {
            return CreatePastedText(textNumber, text, path);
        }

        var display = ContextSelectionNormalizer.ToContextDisplayPath(cwd, path);
        if (isDirectory(path))
        {
            return new InlineContextItem(
                InlineContextKind.Directory,
                path,
                Path.TrimEndingDirectorySeparator(display) + Path.DirectorySeparatorChar);
        }

        return new InlineContextItem(InlineContextKind.File, path, display);
    }

    private static InlineContextItem CreatePastedText(int number, string text, string? fullPath)
    {
        var normalized = PastedTextPolicy.Normalize(text);
        return new InlineContextItem(
            InlineContextKind.PastedText,
            fullPath,
            DisplayPath: fullPath ?? string.Empty,
            Number: number,
            LineCount: PastedTextPolicy.CountLines(normalized),
            CharCount: normalized.Length,
            PreviewText: PastedTextPolicy.BuildPreview(normalized));
    }
}
