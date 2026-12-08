namespace AgentHere.Core.Config;

/// <summary>The app-owned working folder used when no captured or default folder applies.</summary>
public static class ScratchDirectory
{
    public const string FolderName = "AgentHere";

    public static string GetDefaultPath() =>
        ResolvePath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public static string ResolvePath(string userProfileDirectory) =>
        WorkingDirectoryResolver.NormalizeDirectoryPath(Path.Combine(userProfileDirectory, FolderName));
}

public static class DirectoryPaths
{
    public static bool TryNormalize(string? rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        try
        {
            var candidate = WorkingDirectoryResolver.NormalizeDirectoryPath(rawPath);
            if (!Path.IsPathFullyQualified(candidate))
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

    public static bool AreSame(string? left, string? right) =>
        TryNormalize(left, out var normalizedLeft) &&
        TryNormalize(right, out var normalizedRight) &&
        string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);

    public static string GetDisplayName(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return string.IsNullOrWhiteSpace(name) ? path : name;
    }
}

/// <summary>
/// Favorite folders and the Quick Launch default folder. The scratch folder is never stored in the list;
/// a null default means the scratch folder, and a non-null default is always one of the favorites.
/// </summary>
public static class FavoriteDirectoryList
{
    public static AppSettings Normalize(AppSettings settings, string scratchDirectory)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var favorites = NormalizeList(settings.FavoriteDirectories, scratchDirectory);
        var defaultDirectory = NormalizeDefault(settings.QuickLaunchDefaultDirectory, scratchDirectory);
        if (defaultDirectory is not null && !ContainsPath(favorites, defaultDirectory))
        {
            favorites = [.. favorites, defaultDirectory];
        }

        return settings with
        {
            FavoriteDirectories = favorites,
            QuickLaunchDefaultDirectory = defaultDirectory,
        };
    }

    public static bool IsFavorite(AppSettings settings, string? path) =>
        ContainsPath(settings.FavoriteDirectories, path);

    public static bool IsDefault(AppSettings settings, string? path, string scratchDirectory) =>
        string.IsNullOrWhiteSpace(settings.QuickLaunchDefaultDirectory)
            ? DirectoryPaths.AreSame(path, scratchDirectory)
            : DirectoryPaths.AreSame(path, settings.QuickLaunchDefaultDirectory);

    public static AppSettings Add(AppSettings settings, string path, string scratchDirectory)
    {
        if (!DirectoryPaths.TryNormalize(path, out var normalized) ||
            DirectoryPaths.AreSame(normalized, scratchDirectory) ||
            IsFavorite(settings, normalized))
        {
            return settings;
        }

        return settings with { FavoriteDirectories = [.. settings.FavoriteDirectories, normalized] };
    }

    public static AppSettings Remove(AppSettings settings, string path)
    {
        if (!IsFavorite(settings, path))
        {
            return settings;
        }

        return settings with
        {
            FavoriteDirectories = settings.FavoriteDirectories
                .Where(item => !DirectoryPaths.AreSame(item, path))
                .ToArray(),
            QuickLaunchDefaultDirectory = DirectoryPaths.AreSame(settings.QuickLaunchDefaultDirectory, path)
                ? null
                : settings.QuickLaunchDefaultDirectory,
        };
    }

    public static AppSettings Toggle(AppSettings settings, string path, string scratchDirectory) =>
        IsFavorite(settings, path)
            ? Remove(settings, path)
            : Add(settings, path, scratchDirectory);

    public static AppSettings Move(AppSettings settings, string path, int offset)
    {
        var list = settings.FavoriteDirectories.ToList();
        var index = list.FindIndex(item => DirectoryPaths.AreSame(item, path));
        var target = index + offset;
        if (index < 0 || offset == 0 || target < 0 || target >= list.Count)
        {
            return settings;
        }

        var item = list[index];
        list.RemoveAt(index);
        list.Insert(target, item);
        return settings with { FavoriteDirectories = list };
    }

    /// <summary>Sets the default folder; passing the scratch folder or null makes the scratch folder the default.</summary>
    public static AppSettings SetDefault(AppSettings settings, string? path, string scratchDirectory)
    {
        if (string.IsNullOrWhiteSpace(path) || DirectoryPaths.AreSame(path, scratchDirectory))
        {
            return settings with { QuickLaunchDefaultDirectory = null };
        }

        if (!DirectoryPaths.TryNormalize(path, out var normalized))
        {
            return settings;
        }

        var withFavorite = Add(settings, normalized, scratchDirectory);
        var stored = withFavorite.FavoriteDirectories.First(item => DirectoryPaths.AreSame(item, normalized));
        return withFavorite with { QuickLaunchDefaultDirectory = stored };
    }

    private static string[] NormalizeList(IReadOnlyList<string>? raw, string scratchDirectory)
    {
        if (raw is null || raw.Count == 0)
        {
            return [];
        }

        var result = new List<string>(raw.Count);
        foreach (var item in raw)
        {
            if (DirectoryPaths.TryNormalize(item, out var normalized) &&
                !DirectoryPaths.AreSame(normalized, scratchDirectory) &&
                !ContainsPath(result, normalized))
            {
                result.Add(normalized);
            }
        }

        return [.. result];
    }

    private static string? NormalizeDefault(string? raw, string scratchDirectory) =>
        DirectoryPaths.TryNormalize(raw, out var normalized) && !DirectoryPaths.AreSame(normalized, scratchDirectory)
            ? normalized
            : null;

    private static bool ContainsPath(IEnumerable<string>? list, string? path) =>
        list is not null && list.Any(item => DirectoryPaths.AreSame(item, path));
}

public enum FolderSwitcherEntryKind
{
    Scratch = 0,
    Favorite = 1,
    Recent = 2,
}

public sealed record FolderSwitcherEntry(
    string Path,
    string DisplayName,
    FolderSwitcherEntryKind Kind,
    bool IsDefault,
    bool IsCurrent);

public sealed record FolderSwitcherList(
    IReadOnlyList<FolderSwitcherEntry> Favorites,
    IReadOnlyList<FolderSwitcherEntry> Recents,
    int UnfilteredCount)
{
    public IEnumerable<FolderSwitcherEntry> All => Favorites.Concat(Recents);
}

public sealed record FolderSwitcherInput(
    string ScratchDirectory,
    string ScratchDisplayName,
    IReadOnlyList<string> Favorites,
    string? DefaultDirectory,
    IReadOnlyList<string> RecentDirectories,
    string? CurrentDirectory,
    bool IsUnbound,
    string? Filter = null);

/// <summary>Builds the grouped folder switcher list: scratch and favorites first, then recent folders.</summary>
public static class FolderSwitcherListBuilder
{
    public const int MaxRecentEntries = 8;

    /// <summary>The filter box is shown once the unfiltered list has at least this many entries.</summary>
    public const int FilterBoxThreshold = 7;

    public static FolderSwitcherList Build(FolderSwitcherInput input, Func<string, bool>? directoryExists = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var exists = directoryExists ?? Directory.Exists;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasCurrent = !input.IsUnbound && DirectoryPaths.TryNormalize(input.CurrentDirectory, out _);
        var current = hasCurrent ? WorkingDirectoryResolver.NormalizeDirectoryPath(input.CurrentDirectory!) : null;
        var defaultIsScratch = !DirectoryPaths.TryNormalize(input.DefaultDirectory, out var normalizedDefault) ||
            DirectoryPaths.AreSame(normalizedDefault, input.ScratchDirectory);

        var favorites = new List<FolderSwitcherEntry>();
        var scratch = WorkingDirectoryResolver.NormalizeDirectoryPath(input.ScratchDirectory);
        seen.Add(scratch);
        favorites.Add(new FolderSwitcherEntry(
            scratch,
            input.ScratchDisplayName,
            FolderSwitcherEntryKind.Scratch,
            IsDefault: defaultIsScratch,
            IsCurrent: IsSamePath(current, scratch)));

        foreach (var raw in input.Favorites)
        {
            if (!DirectoryPaths.TryNormalize(raw, out var path) || !seen.Add(path) || !exists(path))
            {
                continue;
            }

            favorites.Add(new FolderSwitcherEntry(
                path,
                DirectoryPaths.GetDisplayName(path),
                FolderSwitcherEntryKind.Favorite,
                IsDefault: !defaultIsScratch && IsSamePath(path, normalizedDefault),
                IsCurrent: IsSamePath(current, path)));
        }

        var recents = new List<FolderSwitcherEntry>();
        if (current is not null && !seen.Contains(current) && exists(current))
        {
            seen.Add(current);
            recents.Add(CreateRecent(current, isCurrent: true));
        }

        foreach (var raw in input.RecentDirectories)
        {
            if (recents.Count >= MaxRecentEntries)
            {
                break;
            }

            if (!DirectoryPaths.TryNormalize(raw, out var path) || !seen.Add(path) || !exists(path))
            {
                continue;
            }

            recents.Add(CreateRecent(path, isCurrent: false));
        }

        var unfilteredCount = favorites.Count + recents.Count;
        var tokens = SplitFilter(input.Filter);
        if (tokens.Length == 0)
        {
            return new FolderSwitcherList(favorites, recents, unfilteredCount);
        }

        return new FolderSwitcherList(
            favorites.Where(entry => Matches(entry, tokens)).ToArray(),
            recents.Where(entry => Matches(entry, tokens)).ToArray(),
            unfilteredCount);
    }

    private static FolderSwitcherEntry CreateRecent(string path, bool isCurrent) =>
        new(path, DirectoryPaths.GetDisplayName(path), FolderSwitcherEntryKind.Recent, IsDefault: false, IsCurrent: isCurrent);

    private static bool IsSamePath(string? left, string? right) =>
        left is not null && right is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string[] SplitFilter(string? filter) =>
        string.IsNullOrWhiteSpace(filter)
            ? []
            : filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool Matches(FolderSwitcherEntry entry, string[] tokens) =>
        tokens.All(token =>
            entry.DisplayName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
            entry.Path.Contains(token, StringComparison.OrdinalIgnoreCase));
}
