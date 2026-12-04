namespace AgentHere.Core.Config;

public enum WorkingDirectorySource
{
    Captured = 0,
    Unbound = 1,
    ConfiguredDefault = 2,
    RecentDirectory = 3,
    UserProfile = 4,
}

public sealed record ResolvedWorkingDirectory(
    string? Directory,
    WorkingDirectorySource Source,
    bool IsUnbound);

public static class WorkingDirectoryResolver
{
    public const int DefaultMaxRecentDirectories = 10;

    public static ResolvedWorkingDirectory Resolve(
        string? capturedDirectory,
        string? configuredDefaultDirectory,
        IReadOnlyList<string>? recentDirectories,
        string userProfileDirectory,
        bool requiresWorkingDirectory = true,
        Func<string, bool>? directoryExists = null)
    {
        var exists = directoryExists ?? Directory.Exists;

        if (TryNormalizeExistingDirectory(capturedDirectory, exists, out var normalizedCaptured))
        {
            return new ResolvedWorkingDirectory(normalizedCaptured, WorkingDirectorySource.Captured, IsUnbound: false);
        }

        if (!requiresWorkingDirectory)
        {
            return new ResolvedWorkingDirectory(null, WorkingDirectorySource.Unbound, IsUnbound: true);
        }

        if (TryNormalizeExistingDirectory(configuredDefaultDirectory, exists, out var normalizedDefault))
        {
            return new ResolvedWorkingDirectory(normalizedDefault, WorkingDirectorySource.ConfiguredDefault, IsUnbound: false);
        }

        if (recentDirectories is not null)
        {
            foreach (var candidate in recentDirectories)
            {
                if (TryNormalizeExistingDirectory(candidate, exists, out var normalizedRecent))
                {
                    return new ResolvedWorkingDirectory(normalizedRecent, WorkingDirectorySource.RecentDirectory, IsUnbound: false);
                }
            }
        }

        var normalizedProfile = NormalizeDirectoryPath(userProfileDirectory);
        return new ResolvedWorkingDirectory(normalizedProfile, WorkingDirectorySource.UserProfile, IsUnbound: false);
    }

    public static string? ResolveDirectLaunchDirectory(
        string? explicitDirectoryArgument,
        string? processCurrentDirectory,
        IEnumerable<string?>? ambientDirectories,
        Func<string, bool>? directoryExists = null)
    {
        var exists = directoryExists ?? Directory.Exists;

        if (!string.IsNullOrWhiteSpace(explicitDirectoryArgument))
        {
            var trimmedArg = explicitDirectoryArgument.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(trimmedArg))
            {
                try
                {
                    var candidate = Path.IsPathFullyQualified(trimmedArg)
                        ? trimmedArg
                        : !string.IsNullOrWhiteSpace(processCurrentDirectory)
                            ? Path.GetFullPath(trimmedArg, processCurrentDirectory)
                            : Path.GetFullPath(trimmedArg);

                    if (TryNormalizeExistingDirectory(candidate, exists, out var normalizedExplicit))
                    {
                        return normalizedExplicit;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }

            return null;
        }

        if (!TryNormalizeExistingDirectory(processCurrentDirectory, exists, out var normalizedCurrent))
        {
            return null;
        }

        if (ambientDirectories is not null)
        {
            foreach (var ambient in ambientDirectories)
            {
                if (string.IsNullOrWhiteSpace(ambient))
                {
                    continue;
                }

                try
                {
                    var normalizedAmbient = NormalizeDirectoryPath(ambient);
                    if (string.Equals(normalizedCurrent, normalizedAmbient, StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }
        }

        return normalizedCurrent;
    }

    public static string NormalizeDirectoryPath(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }

    public static IReadOnlyList<string> UpdateRecentDirectories(
        IReadOnlyList<string>? existing,
        string newDirectory,
        int maxItems = DefaultMaxRecentDirectories)
    {
        if (string.IsNullOrWhiteSpace(newDirectory) || maxItems <= 0)
        {
            return existing?.ToArray() ?? [];
        }

        string normalizedNew;
        try
        {
            normalizedNew = NormalizeDirectoryPath(newDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return existing?.ToArray() ?? [];
        }

        var list = new List<string>(maxItems) { normalizedNew };
        if (existing is not null)
        {
            foreach (var item in existing)
            {
                if (list.Count >= maxItems)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(item))
                {
                    continue;
                }

                try
                {
                    var normalizedItem = NormalizeDirectoryPath(item);
                    if (!list.Contains(normalizedItem, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(normalizedItem);
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }
        }

        return list;
    }

    private static bool TryNormalizeExistingDirectory(
        string? rawPath,
        Func<string, bool> exists,
        out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        try
        {
            var candidate = NormalizeDirectoryPath(rawPath);
            if (!Path.IsPathFullyQualified(candidate) || !exists(candidate))
            {
                return false;
            }

            normalized = candidate;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

public static class EntryTargetResolver
{
    public static string? ResolveInitialTargetId(
        LauncherEntryKind entryKind,
        AppSettings settings,
        IReadOnlyList<TargetProfile> activeTargets)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(activeTargets);

        if (activeTargets.Count == 0)
        {
            return null;
        }

        if (entryKind == LauncherEntryKind.QuickLaunch)
        {
            return FindMatchingId(settings.QuickLaunchDefaultTargetId, activeTargets)
                ?? FindMatchingId(settings.LastQuickLaunchTargetId, activeTargets)
                ?? FindMatchingId(settings.LastTargetId, activeTargets)
                ?? activeTargets[0].Id;
        }

        return FindMatchingId(settings.ExplorerDefaultTargetId, activeTargets)
            ?? FindMatchingId(settings.LastTargetId, activeTargets)
            ?? activeTargets[0].Id;
    }

    private static string? FindMatchingId(string? candidateId, IReadOnlyList<TargetProfile> activeTargets)
    {
        if (string.IsNullOrWhiteSpace(candidateId))
        {
            return null;
        }

        var trimmed = candidateId.Trim();
        return activeTargets
            .FirstOrDefault(t => string.Equals(t.Id, trimmed, StringComparison.OrdinalIgnoreCase))
            ?.Id;
    }
}
