using System.Reflection;
using System.Text.Json;

namespace AgentHere.Core.Diagnostics;

public static class ProjectLinks
{
    public const string RepositoryUrl = "https://github.com/Theochenxiyuan/AgentHere";
    public const string ReleasesUrl = "https://github.com/Theochenxiyuan/AgentHere/releases";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/Theochenxiyuan/AgentHere/releases/latest";
}

public sealed record ReleaseCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string? LatestVersion,
    string? ReleaseUrl);

public static class ReleaseVersionComparer
{
    public static ReleaseCheckResult ParseLatestReleaseJson(
        string json,
        string currentVersion)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var tagProp)
            ? tagProp.GetString()
            : null;
        var htmlUrl = root.TryGetProperty("html_url", out var urlProp)
            ? urlProp.GetString()
            : null;
        var isDraft = root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True;
        var isPrerelease = root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True;

        var normalizedCurrent = AppVersionHelper.NormalizeInformationalVersion(currentVersion);
        if (isDraft || isPrerelease || string.IsNullOrWhiteSpace(tagName))
        {
            return new ReleaseCheckResult(false, normalizedCurrent, null, htmlUrl);
        }

        var normalizedLatest = AppVersionHelper.NormalizeInformationalVersion(tagName);
        var hasUpdate = IsNewerVersion(normalizedLatest, normalizedCurrent);
        return new ReleaseCheckResult(
            HasUpdate: hasUpdate,
            CurrentVersion: normalizedCurrent,
            LatestVersion: normalizedLatest,
            ReleaseUrl: string.IsNullOrWhiteSpace(htmlUrl) ? ProjectLinks.ReleasesUrl : htmlUrl);
    }

    public static bool IsNewerVersion(string? candidateVersion, string? currentVersion)
    {
        if (!TryParseNumericVersion(candidateVersion, out var candidateNumbers, out var candidatePre) ||
            !TryParseNumericVersion(currentVersion, out var currentNumbers, out var currentPre))
        {
            return false;
        }

        var maxLen = Math.Max(candidateNumbers.Length, currentNumbers.Length);
        for (var i = 0; i < maxLen; i++)
        {
            var c = i < candidateNumbers.Length ? candidateNumbers[i] : 0;
            var cur = i < currentNumbers.Length ? currentNumbers[i] : 0;
            if (c != cur)
            {
                return c > cur;
            }
        }

        // Stable release (no pre-release suffix) is newer than a pre-release with same numbers.
        if (string.IsNullOrEmpty(candidatePre) && !string.IsNullOrEmpty(currentPre))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(candidatePre) && string.IsNullOrEmpty(currentPre))
        {
            return false;
        }

        return string.Compare(candidatePre, currentPre, StringComparison.OrdinalIgnoreCase) > 0;
    }

    private static bool TryParseNumericVersion(
        string? raw,
        out int[] numbers,
        out string preRelease)
    {
        numbers = [];
        preRelease = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var normalized = AppVersionHelper.NormalizeInformationalVersion(raw);
        var dashIndex = normalized.IndexOf('-');
        var corePart = dashIndex >= 0 ? normalized[..dashIndex] : normalized;
        if (dashIndex >= 0 && dashIndex + 1 < normalized.Length)
        {
            preRelease = normalized[(dashIndex + 1)..];
        }

        var parts = corePart.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var parsed = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var value) || value < 0)
            {
                return false;
            }

            parsed[i] = value;
        }

        numbers = parsed;
        return true;
    }
}

public static class AppVersionHelper
{
    public static string GetDisplayVersion(Assembly? assembly = null)
    {
        var targetAssembly = assembly ?? Assembly.GetEntryAssembly() ?? typeof(AppVersionHelper).Assembly;
        var informational = targetAssembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informational))
        {
            return NormalizeInformationalVersion(informational);
        }

        var version = targetAssembly.GetName().Version;
        return version is null
            ? "0.1.0"
            : $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    public static string NormalizeInformationalVersion(string rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion))
        {
            return "0.1.0";
        }

        var trimmed = rawVersion.Trim();
        var plusIndex = trimmed.IndexOf('+');
        if (plusIndex > 0)
        {
            trimmed = trimmed[..plusIndex];
        }

        return trimmed.TrimStart('v', 'V');
    }
}

public static class DiagnosticsSanitizer
{
    public static string SanitizePath(
        string? value,
        string? userProfilePath = null,
        string? userName = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var result = value;
        var profile = string.IsNullOrWhiteSpace(userProfilePath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : userProfilePath;

        if (!string.IsNullOrWhiteSpace(profile))
        {
            var trimmedProfile = profile.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.IsNullOrWhiteSpace(trimmedProfile))
            {
                result = result.Replace(trimmedProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            }
        }

        var resolvedUserName = string.IsNullOrWhiteSpace(userName)
            ? Environment.UserName
            : userName;
        if (!string.IsNullOrWhiteSpace(resolvedUserName))
        {
            result = result.Replace(
                $@"\Users\{resolvedUserName}\",
                @"\Users\%USERNAME%\",
                StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }
}
