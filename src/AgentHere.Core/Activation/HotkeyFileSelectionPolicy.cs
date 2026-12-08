namespace AgentHere.Core.Activation;

public sealed record CapturedFileSelection(
    IReadOnlyList<string> Paths,
    int TotalSelectedCount);

public static class HotkeyFileSelectionPolicy
{
    public const string ShellViewWindowClass = "SHELLDLL_DefView";

    // Bounds the cross-process COM calls when a large selection is mostly virtual items.
    public const int MaximumInspectedItemCount = ExplorerActivationProtocol.MaximumSelectedPathCount * 4;

    private const string InPlaceEditWindowClass = "Edit";

    /// <summary>
    /// <paramref name="focusClassChain"/> lists window class names from the focused window up to the top-level window.
    /// </summary>
    public static bool IsFocusInFileList(IReadOnlyList<string> focusClassChain)
    {
        ArgumentNullException.ThrowIfNull(focusClassChain);

        if (focusClassChain.Count == 0 ||
            string.Equals(focusClassChain[0], InPlaceEditWindowClass, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return focusClassChain.Any(className =>
            string.Equals(className, ShellViewWindowClass, StringComparison.OrdinalIgnoreCase));
    }

    public static CapturedFileSelection? Select(
        IReadOnlyList<string?> candidatePaths,
        int totalSelectedCount,
        Func<string, bool>? fileExists = null,
        Func<string, bool>? directoryExists = null)
    {
        ArgumentNullException.ThrowIfNull(candidatePaths);

        var isFile = fileExists ?? File.Exists;
        var isDirectory = directoryExists ?? Directory.Exists;
        var paths = new List<string>(Math.Min(candidatePaths.Count, ExplorerActivationProtocol.MaximumSelectedPathCount));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in candidatePaths)
        {
            if (paths.Count >= ExplorerActivationProtocol.MaximumSelectedPathCount)
            {
                break;
            }

            if (!TryNormalizeFileSystemPath(candidate, out var normalized) ||
                !(isFile(normalized) || isDirectory(normalized)) ||
                !seen.Add(normalized))
            {
                continue;
            }

            paths.Add(normalized);
        }

        // Explorer re-selects the folder it just left after Back / Up, so a lone folder is treated as no selection.
        if (paths.Count == 0 || (paths.Count == 1 && isDirectory(paths[0])))
        {
            return null;
        }

        return new CapturedFileSelection(paths, Math.Max(totalSelectedCount, paths.Count));
    }

    public static bool IsTruncated(CapturedFileSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return selection.Paths.Count >= ExplorerActivationProtocol.MaximumSelectedPathCount &&
               selection.TotalSelectedCount > selection.Paths.Count;
    }

    private static bool TryNormalizeFileSystemPath(string? rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        var trimmed = rawPath.Trim();
        if (trimmed.StartsWith("::", StringComparison.Ordinal) || !Path.IsPathFullyQualified(trimmed))
        {
            return false;
        }

        try
        {
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            normalized = string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                ? full
                : Path.TrimEndingDirectorySeparator(full);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
