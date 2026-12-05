namespace AgentHere.Core.History;

/// <param name="DirectoryKey">A key from <see cref="PromptHistoryDirectories"/>; <c>null</c> keeps every folder.</param>
public sealed record PromptHistoryFilter(
    string? SearchText = null,
    string? TargetId = null,
    string? DirectoryKey = null);

public enum PromptHistorySortOrder
{
    LastUsed,
    UseCount,
}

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

    public static string NormalizePromptKey(string? prompt) => prompt?.Trim() ?? string.Empty;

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
    /// Merges a launch into the history: the same prompt text (ignoring surrounding whitespace) keeps a single
    /// entry whose context, result, and timestamps follow the latest launch. Empty prompts are not recorded.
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

        var key = NormalizePromptKey(launch.Prompt);
        if (key.Length == 0)
        {
            recorded = null;
            return entries;
        }

        var existing = entries.FirstOrDefault(e => string.Equals(NormalizePromptKey(e.Prompt), key, StringComparison.Ordinal));
        recorded = existing is null
            ? launch with
            {
                Id = Guid.NewGuid().ToString("N"),
                Prompt = key,
                FirstUsedAt = now,
                LastUsedAt = now,
                UseCount = 1,
            }
            : launch with
            {
                Id = existing.Id,
                Prompt = key,
                FirstUsedAt = existing.FirstUsedAt,
                LastUsedAt = now,
                UseCount = Math.Max(1, existing.UseCount) + 1,
            };

        var merged = new List<PromptHistoryEntry>(entries.Count + 1) { recorded };
        merged.AddRange(entries.Where(e => !ReferenceEquals(e, existing)));
        return SortAndTrim(merged, maxEntries);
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

    /// <summary>Puts a removed entry back (undo). Skipped when the same prompt has been recorded again meanwhile.</summary>
    public static IReadOnlyList<PromptHistoryEntry> Restore(
        IReadOnlyList<PromptHistoryEntry> entries,
        PromptHistoryEntry entry,
        int maxEntries = MaxEntries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(entry);

        var key = NormalizePromptKey(entry.Prompt);
        if (key.Length == 0 ||
            entries.Any(e => string.Equals(e.Id, entry.Id, StringComparison.Ordinal) ||
                             string.Equals(NormalizePromptKey(e.Prompt), key, StringComparison.Ordinal)))
        {
            return entries;
        }

        return SortAndTrim([.. entries, entry], maxEntries);
    }

    /// <summary>Repairs entries read from disk: drops empty prompts, fills ids, merges duplicates, sorts, and trims.</summary>
    public static IReadOnlyList<PromptHistoryEntry> Normalize(
        IEnumerable<PromptHistoryEntry?>? entries,
        int maxEntries = MaxEntries)
    {
        if (entries is null)
        {
            return [];
        }

        var byKey = new Dictionary<string, PromptHistoryEntry>(StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in entries)
        {
            if (raw is null)
            {
                continue;
            }

            var key = NormalizePromptKey(raw.Prompt);
            if (key.Length == 0)
            {
                continue;
            }

            var lastUsed = raw.LastUsedAt == default ? raw.FirstUsedAt : raw.LastUsedAt;
            var firstUsed = raw.FirstUsedAt == default || raw.FirstUsedAt > lastUsed ? lastUsed : raw.FirstUsedAt;
            var cleaned = raw with
            {
                Prompt = key,
                FirstUsedAt = firstUsed,
                LastUsedAt = lastUsed,
                UseCount = Math.Max(1, raw.UseCount),
                WorkingDirectory = raw.WorkingDirectory ?? string.Empty,
                TargetId = raw.TargetId?.Trim() ?? string.Empty,
                SelectedPaths = raw.SelectedPaths?.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() ?? [],
                LastError = raw.LastResult == PromptLaunchResult.Failed ? raw.LastError : null,
            };

            if (!byKey.TryGetValue(key, out var kept) || cleaned.LastUsedAt > kept.LastUsedAt)
            {
                byKey[key] = cleaned;
            }
        }

        var result = new List<PromptHistoryEntry>(byKey.Count);
        foreach (var entry in byKey.Values.OrderByDescending(e => e.LastUsedAt))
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

    /// <summary>Orders entries for display; entries with the same use count stay most recent first.</summary>
    public static IReadOnlyList<PromptHistoryEntry> Sort(
        IReadOnlyList<PromptHistoryEntry> entries,
        PromptHistorySortOrder order)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return order == PromptHistorySortOrder.UseCount
            ? entries.OrderByDescending(e => e.UseCount).ThenByDescending(e => e.LastUsedAt).ToArray()
            : entries.OrderByDescending(e => e.LastUsedAt).ToArray();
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
            .OrderByDescending(e => e.LastUsedAt)
            .Take(Math.Max(0, maxEntries))
            .ToArray();
}
