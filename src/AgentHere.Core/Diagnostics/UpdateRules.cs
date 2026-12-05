using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentHere.Core.Diagnostics;

public static partial class Sha256Sums
{
    /// <summary>Parses <c>sha256sum</c>-style lines (<c>&lt;hash&gt;  &lt;name&gt;</c> or <c>&lt;hash&gt; *&lt;name&gt;</c>).</summary>
    public static IReadOnlyDictionary<string, string> Parse(string? content)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(content))
        {
            return result;
        }

        foreach (var rawLine in content.TrimStart('\uFEFF').Split('\n'))
        {
            var match = LinePattern().Match(rawLine.Trim());
            if (!match.Success)
            {
                continue;
            }

            var name = match.Groups["name"].Value.Trim();
            if (name.Length > 0)
            {
                result.TryAdd(name, match.Groups["hash"].Value.ToLowerInvariant());
            }
        }

        return result;
    }

    public static string? FindHash(string? content, string fileName) =>
        Parse(content).TryGetValue(fileName, out var hash) ? hash : null;

    public static bool HashesEqual(string? expected, string? actual) =>
        !string.IsNullOrWhiteSpace(expected) &&
        !string.IsNullOrWhiteSpace(actual) &&
        string.Equals(expected.Trim(), actual.Trim(), StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?<hash>[0-9a-fA-F]{64})\s+\*?(?<name>.+)$")]
    private static partial Regex LinePattern();
}

public static class UpdateSignerTrust
{
    /// <summary><see cref="System.Reflection.AssemblyMetadataAttribute"/> key injected at build time.</summary>
    public const string MetadataKey = "UpdateSignerThumbprints";

    /// <summary>
    /// Returns normalized SHA-1 certificate thumbprints from a <c>;</c>, <c>,</c> or line separated list.
    /// Spaces inside an entry are ignored so thumbprints copied from the certificate dialog also work.
    /// </summary>
    public static IReadOnlyList<string> ParseThumbprints(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var result = new List<string>();
        foreach (var token in raw.Split([';', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = NormalizeThumbprint(token);
            if (normalized is not null && !result.Contains(normalized, StringComparer.Ordinal))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    public static string? NormalizeThumbprint(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var compact = new string(raw.Where(c => !char.IsWhiteSpace(c) && c != ':' && c != '\u200E').ToArray());
        return compact.Length == 40 && compact.All(char.IsAsciiHexDigit)
            ? compact.ToUpperInvariant()
            : null;
    }

    public static bool IsTrusted(string? signerThumbprint, IReadOnlyCollection<string> trustedThumbprints)
    {
        var normalized = NormalizeThumbprint(signerThumbprint);
        return normalized is not null && trustedThumbprints.Contains(normalized, StringComparer.Ordinal);
    }
}

public static class AuthenticodeVerdicts
{
    private const int CertEExpired = unchecked((int)0x800B0101);
    private const int CertEUntrustedRoot = unchecked((int)0x800B0109);
    private const int CertEChaining = unchecked((int)0x800B010A);

    /// <summary>
    /// Whether a <c>WinVerifyTrust</c> result still proves the file digest matches its signature.
    /// Chain trust is not required: the signer is pinned by thumbprint instead.
    /// </summary>
    public static bool IsSignatureIntact(int winVerifyTrustResult) =>
        winVerifyTrustResult is 0 or CertEExpired or CertEUntrustedRoot or CertEChaining;
}

public static class UpdateCheckSchedule
{
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(24);

    public static bool IsAutoCheckDue(DateTimeOffset? lastCheckUtc, DateTimeOffset nowUtc)
    {
        if (lastCheckUtc is not { } last)
        {
            return true;
        }

        // A last check in the future means the clock moved backwards; do not wait a day to recover.
        return last > nowUtc || nowUtc - last >= AutoCheckInterval;
    }

    public static bool IsSkipped(string? version, string? skippedVersion) =>
        !string.IsNullOrWhiteSpace(version) &&
        !string.IsNullOrWhiteSpace(skippedVersion) &&
        string.Equals(
            AppVersionHelper.NormalizeInformationalVersion(version),
            AppVersionHelper.NormalizeInformationalVersion(skippedVersion),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Automatic checks stay quiet about a skipped version; manual checks always show it.</summary>
    public static bool ShouldNotify(string? latestVersion, string? skippedVersion, bool isManualCheck) =>
        !string.IsNullOrWhiteSpace(latestVersion) &&
        (isManualCheck || !IsSkipped(latestVersion, skippedVersion));
}

public static class UpdateInstallLocation
{
    public static bool IsSameDirectory(string? installLocation, string? baseDirectory)
    {
        var left = NormalizeDirectory(installLocation);
        var right = NormalizeDirectory(baseDirectory);
        return left is not null && right is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var trimmed = path.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(trimmed))
            {
                return null;
            }

            return Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}

public static partial class UpdateDownloadCleanup
{
    public const string PartialSuffix = ".download";

    /// <summary>
    /// Decides whether a file in the updates folder can go. With a target version only that installer is kept;
    /// without one (at startup) installers newer than the running version are kept for a later install.
    /// </summary>
    public static bool ShouldDelete(string fileName, string currentVersion, string? targetVersion)
    {
        var match = InstallerPattern().Match(fileName);
        if (!match.Success)
        {
            return true;
        }

        var version = match.Groups["version"].Value;
        if (!string.IsNullOrWhiteSpace(targetVersion))
        {
            return !string.Equals(
                fileName,
                ReleaseVersionComparer.GetInstallerAssetName(targetVersion),
                StringComparison.OrdinalIgnoreCase);
        }

        return !ReleaseVersionComparer.IsNewerVersion(version, currentVersion);
    }

    [GeneratedRegex(@"^AgentHere-Setup-(?<version>\d+\.\d+\.\d+)-win-x64\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex InstallerPattern();
}

public sealed record UpdateState
{
    public DateTimeOffset? LastCheckUtc { get; init; }
    public string? SkippedVersion { get; init; }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    /// <summary>Unreadable or corrupt content yields an empty state.</summary>
    public static UpdateState Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new UpdateState();
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<UpdateState>(json, JsonOptions);
            if (parsed is null)
            {
                return new UpdateState();
            }

            return parsed with
            {
                SkippedVersion = string.IsNullOrWhiteSpace(parsed.SkippedVersion)
                    ? null
                    : AppVersionHelper.NormalizeInformationalVersion(parsed.SkippedVersion),
            };
        }
        catch (JsonException)
        {
            return new UpdateState();
        }
    }

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);
}

public enum UpdateInstallerExitKind
{
    Succeeded,
    Canceled,
    Failed,
}

public static class UpdateInstallerExit
{
    public const string RelaunchSwitch = "/AGENTHERE_RELAUNCH";
    public const string Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART " + RelaunchSwitch;

    /// <summary>Win32 <c>ERROR_CANCELLED</c>, returned when the UAC prompt is dismissed.</summary>
    public const int ElevationCanceled = 1223;

    /// <remarks>Inno Setup uses 2 for a cancel before installation starts and 5 for a cancel during it.</remarks>
    public static UpdateInstallerExitKind Classify(int exitCode) => exitCode switch
    {
        0 => UpdateInstallerExitKind.Succeeded,
        2 or 5 or ElevationCanceled => UpdateInstallerExitKind.Canceled,
        _ => UpdateInstallerExitKind.Failed,
    };
}
