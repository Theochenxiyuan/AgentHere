namespace AgentHere.Core.Activation;

public enum ExplorerIntegrationMode
{
    SparsePackage = 0,
    ClassicRegistry = 1,
}

public static class ExplorerIntegrationModeNames
{
    public const string Auto = "auto";
    public const string Modern = "modern";
    public const string Classic = "classic";

    public static bool TryParse(string? value, out ExplorerIntegrationMode mode)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            mode = default;
            return false;
        }

        switch (value.Trim().ToLowerInvariant())
        {
            case Modern:
            case "sparse":
            case "sparse-package":
            case "sparsepackage":
                mode = ExplorerIntegrationMode.SparsePackage;
                return true;
            case Classic:
            case "registry":
            case "classic-registry":
            case "classicregistry":
                mode = ExplorerIntegrationMode.ClassicRegistry;
                return true;
            default:
                mode = default;
                return false;
        }
    }

    public static string ToCliValue(ExplorerIntegrationMode mode) => mode switch
    {
        ExplorerIntegrationMode.SparsePackage => Modern,
        ExplorerIntegrationMode.ClassicRegistry => Classic,
        _ => Classic,
    };
}

public static class ExplorerIntegrationPolicy
{
    public const int Windows11FirstBuild = 22000;

    public static bool SupportsSparsePackage(Version? osVersion)
    {
        if (osVersion is null)
        {
            return false;
        }

        return osVersion.Major > 10 ||
            (osVersion.Major == 10 && osVersion.Build >= Windows11FirstBuild);
    }

    public static ExplorerIntegrationMode ResolvePreferredMode(
        bool supportsSparsePackage,
        bool isWindowsClassicMenuEnabled,
        ExplorerIntegrationMode? currentlyRegisteredMode = null,
        ExplorerIntegrationMode? requestedMode = null)
    {
        if (!supportsSparsePackage)
        {
            return ExplorerIntegrationMode.ClassicRegistry;
        }

        if (requestedMode.HasValue)
        {
            return requestedMode.Value;
        }

        if (currentlyRegisteredMode.HasValue)
        {
            return currentlyRegisteredMode.Value;
        }

        return isWindowsClassicMenuEnabled
            ? ExplorerIntegrationMode.ClassicRegistry
            : ExplorerIntegrationMode.SparsePackage;
    }

    public static bool ShouldConfirmModeSwitch(
        bool hasAnyRegistration,
        bool isRegisteredInTargetMode) =>
        hasAnyRegistration && !isRegisteredInTargetMode;

    public static bool WillModeSwitchRequireAppRestart(
        bool supportsSparsePackage,
        ExplorerIntegrationMode targetMode,
        bool hasRemovablePackage,
        bool requiresCleanRemoval)
    {
        if (!supportsSparsePackage || !hasRemovablePackage)
        {
            return false;
        }

        return targetMode == ExplorerIntegrationMode.ClassicRegistry || requiresCleanRemoval;
    }
}

public static class UserPathEditor
{
    public static bool ContainsDirectory(string? currentPath, string directory)
    {
        var target = NormalizeEntry(directory);
        if (string.IsNullOrEmpty(target) || string.IsNullOrWhiteSpace(currentPath))
        {
            return false;
        }

        foreach (var rawEntry in currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(NormalizeEntry(rawEntry), target, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string AddDirectory(string? currentPath, string directory)
    {
        var cleanedDirectory = directory.Trim().Trim('"');
        var normalizedTarget = NormalizeEntry(cleanedDirectory);
        if (string.IsNullOrEmpty(normalizedTarget))
        {
            return currentPath ?? string.Empty;
        }

        var entries = new List<string>();
        var alreadyPresent = false;
        if (!string.IsNullOrWhiteSpace(currentPath))
        {
            foreach (var rawEntry in currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = rawEntry.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                if (string.Equals(NormalizeEntry(trimmed), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    if (!alreadyPresent)
                    {
                        entries.Add(trimmed);
                        alreadyPresent = true;
                    }

                    continue;
                }

                entries.Add(trimmed);
            }
        }

        if (!alreadyPresent)
        {
            entries.Add(cleanedDirectory);
        }

        return string.Join(';', entries);
    }

    public static string RemoveDirectory(string? currentPath, string directory)
    {
        var normalizedTarget = NormalizeEntry(directory);
        if (string.IsNullOrEmpty(normalizedTarget) || string.IsNullOrWhiteSpace(currentPath))
        {
            return currentPath ?? string.Empty;
        }

        var entries = new List<string>();
        foreach (var rawEntry in currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = rawEntry.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (string.Equals(NormalizeEntry(trimmed), normalizedTarget, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add(trimmed);
        }

        return string.Join(';', entries);
    }

    private static string NormalizeEntry(string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry))
        {
            return string.Empty;
        }

        var trimmed = entry.Trim().Trim('"').Replace('/', '\\');
        if (trimmed.Length == 3 && trimmed[1] == ':' && trimmed[2] == '\\')
        {
            return trimmed;
        }

        return trimmed.TrimEnd('\\');
    }
}
