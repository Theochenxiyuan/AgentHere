namespace AgentHere.Core.History;

/// <summary>A folder the history list can be narrowed to. <see cref="Path"/> is <c>null</c> for the unbound option.</summary>
public sealed record PromptHistoryDirectoryOption(string Key, string? Path, string Label)
{
    public bool IsUnbound => Path is null;
}

/// <summary>Groups history entries by the folder they were launched in.</summary>
public static class PromptHistoryDirectories
{
    /// <summary>Key shared by launches made without a bound folder; <c>*</c> cannot appear in a Windows path.</summary>
    public const string UnboundKey = "*";

    /// <summary>
    /// Distinct folders ordered by their most recent launch. Labels use the folder name, add the parent folder when
    /// names collide, and fall back to the full path when that still collides. The unbound option, if any, comes last.
    /// </summary>
    public static IReadOnlyList<PromptHistoryDirectoryOption> GetOptions(IReadOnlyList<PromptHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var lastUsedByPath = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        var hasUnbound = false;
        foreach (var entry in entries)
        {
            if (entry.IsUnboundWorkspace)
            {
                hasUnbound = true;
                continue;
            }

            var path = NormalizeDirectory(entry.WorkingDirectory);
            if (path is null)
            {
                continue;
            }

            if (!lastUsedByPath.TryGetValue(path, out var lastUsed) || entry.LastUsedAt > lastUsed)
            {
                lastUsedByPath[path] = entry.LastUsedAt;
            }
        }

        var paths = lastUsedByPath
            .OrderByDescending(p => p.Value)
            .Select(p => p.Key)
            .ToArray();
        var labels = Disambiguate(paths, i => GetLeafName(paths[i]), i => GetParentQualifiedName(paths[i]));
        labels = Disambiguate(paths, i => labels[i], i => paths[i]);

        var options = new List<PromptHistoryDirectoryOption>(paths.Length + 1);
        for (var i = 0; i < paths.Length; i++)
        {
            options.Add(new PromptHistoryDirectoryOption(paths[i], paths[i], labels[i]));
        }

        if (hasUnbound)
        {
            options.Add(new PromptHistoryDirectoryOption(UnboundKey, null, string.Empty));
        }

        return options;
    }

    public static string? GetKey(PromptHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.IsUnboundWorkspace ? UnboundKey : NormalizeDirectory(entry.WorkingDirectory);
    }

    public static bool Matches(PromptHistoryEntry entry, string key) =>
        string.Equals(GetKey(entry), NormalizeKey(key), StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeKey(string key) =>
        string.Equals(key, UnboundKey, StringComparison.Ordinal) ? UnboundKey : NormalizeDirectory(key);

    private static string[] Disambiguate(string[] paths, Func<int, string> primary, Func<int, string> fallback)
    {
        var candidates = paths.Select((p, i) => primary(i)).ToArray();
        var counts = candidates
            .GroupBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return candidates.Select((c, i) => counts[c] > 1 ? fallback(i) : c).ToArray();
    }

    private static string GetLeafName(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private static string GetParentQualifiedName(string path)
    {
        var leaf = System.IO.Path.GetFileName(path);
        var parent = System.IO.Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(leaf) || string.IsNullOrEmpty(parent))
        {
            return path;
        }

        var parentName = System.IO.Path.GetFileName(parent);
        if (string.IsNullOrEmpty(parentName))
        {
            parentName = parent.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        }

        return parentName + System.IO.Path.DirectorySeparatorChar + leaf;
    }

    private static string? NormalizeDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        return System.IO.Path.TrimEndingDirectorySeparator(directory.Trim());
    }
}
