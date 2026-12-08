using AgentHere.Core.Config;

namespace AgentHere.Core.History;

/// <param name="DirectoryKey">A key from <see cref="PromptHistoryDirectories"/>; <c>null</c> keeps every folder.</param>
public sealed record PromptHistoryFilter(
    string? SearchText = null,
    string? TargetId = null,
    string? DirectoryKey = null);

public enum RelativeTimeUnit
{
    JustNow,
    Minutes,
    Hours,
    Yesterday,
    Days,
    Date,
}

public readonly record struct RelativeTimeBucket(RelativeTimeUnit Unit, int Value);

public static class PromptHistoryOperations
{
    public const int MaxEntries = 200;
    public const int QuickListCount = 10;

    public static string NormalizePrompt(string? prompt) => prompt?.Trim() ?? string.Empty;

    public static string GetFirstLine(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return string.Empty;
        }

        foreach (var line in prompt.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0)
            {
                return trimmed;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Appends a launch to the history without deduplicating: every non-empty launch is recorded as its own entry.
    /// Empty prompts are skipped.
    /// </summary>
    public static IReadOnlyList<PromptHistoryEntry> Record(
        IReadOnlyList<PromptHistoryEntry> entries,
        PromptHistoryEntry launch,
        DateTimeOffset now,
        out PromptHistoryEntry? recorded,
        int maxEntries = MaxEntries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(launch);

        var prompt = NormalizePrompt(launch.Prompt);
        if (prompt.Length == 0)
        {
            recorded = null;
            return entries;
        }

        recorded = launch with
        {
            Id = Guid.NewGuid().ToString("N"),
            Prompt = prompt,
            LaunchedAt = now,
        };

        var next = new List<PromptHistoryEntry>(entries.Count + 1) { recorded };
        next.AddRange(entries);
        return SortAndTrim(next, maxEntries);
    }

    public static IReadOnlyList<PromptHistoryEntry> Remove(
        IReadOnlyList<PromptHistoryEntry> entries,
        string id,
        out PromptHistoryEntry? removed)
    {
        ArgumentNullException.ThrowIfNull(entries);

        removed = entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
        if (removed is null)
        {
            return entries;
        }

        var target = removed;
        return entries.Where(e => !ReferenceEquals(e, target)).ToArray();
    }

    /// <summary>Puts a removed entry back (undo). Skipped when an entry with the same id already exists.</summary>
    public static IReadOnlyList<PromptHistoryEntry> Restore(
        IReadOnlyList<PromptHistoryEntry> entries,
        PromptHistoryEntry entry,
        int maxEntries = MaxEntries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(entry);

        var prompt = NormalizePrompt(entry.Prompt);
        if (prompt.Length == 0 ||
            entries.Any(e => string.Equals(e.Id, entry.Id, StringComparison.Ordinal)))
        {
            return entries;
        }

        return SortAndTrim([.. entries, entry], maxEntries);
    }

    /// <summary>Repairs entries read from disk: drops empty or undated entries, fills unique ids, sorts, and trims.</summary>
    public static IReadOnlyList<PromptHistoryEntry> Normalize(
        IEnumerable<PromptHistoryEntry?>? entries,
        int maxEntries = MaxEntries)
    {
        if (entries is null)
        {
            return [];
        }

        var cleanedList = new List<PromptHistoryEntry>();
        foreach (var raw in entries)
        {
            if (raw is null || raw.LaunchedAt == default)
            {
                continue;
            }

            var prompt = NormalizePrompt(raw.Prompt);
            if (prompt.Length == 0)
            {
                continue;
            }

            cleanedList.Add(raw with
            {
                Prompt = prompt,
                WorkingDirectory = raw.WorkingDirectory ?? string.Empty,
                TargetId = raw.TargetId?.Trim() ?? string.Empty,
                SelectedPaths = raw.SelectedPaths?.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() ?? [],
                LastError = raw.LastResult == PromptLaunchResult.Failed ? raw.LastError : null,
            });
        }

        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<PromptHistoryEntry>(cleanedList.Count);
        foreach (var entry in cleanedList.OrderByDescending(e => e.LaunchedAt))
        {
            var id = string.IsNullOrWhiteSpace(entry.Id) || !usedIds.Add(entry.Id)
                ? Guid.NewGuid().ToString("N")
                : entry.Id;
            usedIds.Add(id);
            result.Add(entry with { Id = id });
        }

        return result.Take(Math.Max(0, maxEntries)).ToArray();
    }

    public static IReadOnlyList<PromptHistoryEntry> Filter(
        IReadOnlyList<PromptHistoryEntry> entries,
        PromptHistoryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(filter);

        var terms = string.IsNullOrWhiteSpace(filter.SearchText)
            ? []
            : filter.SearchText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var targetId = string.IsNullOrWhiteSpace(filter.TargetId) ? null : filter.TargetId.Trim();
        var directoryKey = string.IsNullOrWhiteSpace(filter.DirectoryKey) ? null : filter.DirectoryKey;

        return entries
            .Where(e => directoryKey is null || PromptHistoryDirectories.Matches(e, directoryKey))
            .Where(e => targetId is null || string.Equals(e.TargetId, targetId, StringComparison.OrdinalIgnoreCase))
            .Where(e => terms.All(term =>
                e.Prompt.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!e.IsUnboundWorkspace && e.WorkingDirectory.Contains(term, StringComparison.OrdinalIgnoreCase))))
            .ToArray();
    }

    /// <summary>
    /// Absolute paths (case-insensitive) of the files attached to <paramref name="entries"/>, so pasted images and texts
    /// they point to outlive the 7-day pasted file pruning for as long as the entries are kept.
    /// </summary>
    public static IReadOnlySet<string> GetAttachedPaths(IEnumerable<PromptHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in entries.SelectMany(e => e.SelectedPaths))
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            try
            {
                paths.Add(Path.GetFullPath(path.Trim()));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }

        return paths;
    }

    /// <summary>Drops entries whose <see cref="PromptHistoryEntry.LaunchedAt"/> is older than the retention window.</summary>
    public static IReadOnlyList<PromptHistoryEntry> PruneExpired(
        IReadOnlyList<PromptHistoryEntry> entries,
        string? retention,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var maxAge = PromptHistoryRetentionModes.GetMaxAge(retention);
        if (maxAge is null || entries.Count == 0)
        {
            return entries;
        }

        var cutoff = now - maxAge.Value;
        if (entries.All(e => e.LaunchedAt >= cutoff))
        {
            return entries;
        }

        return entries.Where(e => e.LaunchedAt >= cutoff).ToArray();
    }

    public static RelativeTimeBucket GetRelativeTime(DateTimeOffset time, DateTimeOffset now)
    {
        var delta = now - time;
        if (delta < TimeSpan.FromMinutes(1))
        {
            return new RelativeTimeBucket(RelativeTimeUnit.JustNow, 0);
        }

        if (delta < TimeSpan.FromHours(1))
        {
            return new RelativeTimeBucket(RelativeTimeUnit.Minutes, (int)delta.TotalMinutes);
        }

        var localTimeDate = time.ToOffset(now.Offset).Date;
        var dayDifference = (now.Date - localTimeDate).Days;
        if (dayDifference <= 0)
        {
            return new RelativeTimeBucket(RelativeTimeUnit.Hours, Math.Max(1, (int)delta.TotalHours));
        }

        if (dayDifference == 1)
        {
            return new RelativeTimeBucket(RelativeTimeUnit.Yesterday, 1);
        }

        return dayDifference < 7
            ? new RelativeTimeBucket(RelativeTimeUnit.Days, dayDifference)
            : new RelativeTimeBucket(RelativeTimeUnit.Date, 0);
    }

    private static IReadOnlyList<PromptHistoryEntry> SortAndTrim(IEnumerable<PromptHistoryEntry> entries, int maxEntries) =>
        entries
            .OrderByDescending(e => e.LaunchedAt)
            .Take(Math.Max(0, maxEntries))
            .ToArray();
}
