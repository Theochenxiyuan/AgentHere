namespace AgentHere.Core.Activation;

public sealed record NormalizedSelectionContext(
    string WorkingDirectory,
    IReadOnlyList<string> SelectedPaths);

public static class ContextSelectionNormalizer
{
    public static NormalizedSelectionContext Normalize(
        string workingDirectory,
        IReadOnlyList<string> selectedPaths,
        Func<string, bool>? isDirectory = null)
    {
        var checkDirectory = isDirectory ?? Directory.Exists;
        var normalizedCwd = NormalizePath(workingDirectory);
        var normalizedSelected = selectedPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(NormalizePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => !string.Equals(path, normalizedCwd, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        // When a single directory is selected, promote it to cwd with no redundant file list.
        if (normalizedSelected.Length == 1 && checkDirectory(normalizedSelected[0]))
        {
            return new NormalizedSelectionContext(normalizedSelected[0], []);
        }

        return new NormalizedSelectionContext(normalizedCwd, normalizedSelected);
    }

    public static string ToContextDisplayPath(string cwd, string fullPath)
    {
        if (string.IsNullOrWhiteSpace(cwd) || string.IsNullOrWhiteSpace(fullPath))
        {
            return fullPath;
        }

        var normalizedCwd = NormalizePath(cwd);
        var normalizedFull = NormalizePath(fullPath);

        var cwdRoot = Path.GetPathRoot(normalizedCwd);
        var pathRoot = Path.GetPathRoot(normalizedFull);
        if (!string.Equals(cwdRoot, pathRoot, StringComparison.OrdinalIgnoreCase))
        {
            return normalizedFull;
        }

        var relative = Path.GetRelativePath(normalizedCwd, normalizedFull);
        if (string.IsNullOrEmpty(relative) ||
            relative == "." ||
            relative == ".." ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
        {
            return normalizedFull;
        }

        return relative;
    }

    private static string NormalizePath(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }
}
