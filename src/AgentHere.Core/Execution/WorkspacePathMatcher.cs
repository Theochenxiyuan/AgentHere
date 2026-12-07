using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

/// <summary>
/// Recognizes workspace-local paths that an agent mentions in inline code spans or Markdown link targets.
/// Only syntax is checked here; callers confirm that the resolved path exists before linking it.
/// </summary>
public static partial class WorkspacePathMatcher
{
    private const int MaxCandidateLength = 400;

    private static readonly char[] InvalidPathChars = ['<', '>', '"', '|', '?', '*', '\r', '\n', '\t'];

    /// <summary>Returns the full, separator-trimmed workspace root, or null when paths under it must not be probed.</summary>
    public static string? NormalizeWorkspaceRoot(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        var trimmed = root.Trim();
        if (IsNetworkPath(trimmed) || !Path.IsPathFullyQualified(trimmed))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>The raw target first, then its percent-decoded form when it differs.</summary>
    public static IReadOnlyList<string> GetLinkTargetCandidates(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return [];
        }

        if (!url.Contains('%', StringComparison.Ordinal))
        {
            return [url];
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(url);
        }
        catch (UriFormatException)
        {
            return [url];
        }

        return string.Equals(decoded, url, StringComparison.Ordinal) ? [url] : [url, decoded];
    }

    /// <summary>
    /// Resolves <paramref name="candidate"/> to a full path strictly inside <paramref name="normalizedRoot"/>
    /// (a value from <see cref="NormalizeWorkspaceRoot"/>), dropping a trailing line / column suffix.
    /// </summary>
    public static string? TryResolve(string? candidate, string? normalizedRoot)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrEmpty(normalizedRoot))
        {
            return null;
        }

        var text = StripWrapping(candidate.Trim());
        if (text.Length is 0 or > MaxCandidateLength)
        {
            return null;
        }

        if (text.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc)
            {
                return null;
            }

            text = uri.LocalPath;
        }
        else if (UriSchemePrefix().IsMatch(text))
        {
            return null;
        }

        text = LineSuffix().Replace(text, string.Empty);
        if (text.Length == 0 || IsNetworkPath(text) || text.IndexOfAny(InvalidPathChars) >= 0)
        {
            return null;
        }

        // A colon is only valid as a drive separator; anything else is an alternate data stream or not a path.
        var colon = text.LastIndexOf(':');
        if (colon >= 0 && colon != 1)
        {
            return null;
        }

        if (!LooksLikePath(text))
        {
            return null;
        }

        string fullPath;
        try
        {
            if (Path.IsPathFullyQualified(text))
            {
                fullPath = Path.GetFullPath(text);
            }
            else if (Path.IsPathRooted(text))
            {
                return null;
            }
            else
            {
                fullPath = Path.GetFullPath(Path.Combine(normalizedRoot, text));
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        fullPath = Path.TrimEndingDirectorySeparator(fullPath);
        return IsStrictlyUnder(fullPath, normalizedRoot) ? fullPath : null;
    }

    private static string StripWrapping(string text)
    {
        while (text.Length >= 2 &&
               ((text[0] == '"' && text[^1] == '"') ||
                (text[0] == '\'' && text[^1] == '\'') ||
                (text[0] == '<' && text[^1] == '>')))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    private static bool LooksLikePath(string text)
    {
        if (text.Contains('/', StringComparison.Ordinal) || text.Contains('\\', StringComparison.Ordinal))
        {
            return true;
        }

        // A bare name only counts when it carries an extension, so plain words such as `true` or `main` never link.
        return Path.GetExtension(text).Length > 1;
    }

    private static bool IsNetworkPath(string text) =>
        text.StartsWith(@"\\", StringComparison.Ordinal) ||
        text.StartsWith("//", StringComparison.Ordinal) ||
        text.StartsWith(@"\/", StringComparison.Ordinal) ||
        text.StartsWith(@"/\", StringComparison.Ordinal);

    private static bool IsStrictlyUnder(string fullPath, string root)
    {
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return fullPath.Length > prefix.Length && fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"(?:#L\d+(?:C\d+)?(?:-L?\d+(?:C\d+)?)?|(?::\d+){1,2}(?:-\d+(?::\d+)?)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex LineSuffix();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]+:", RegexOptions.CultureInvariant)]
    private static partial Regex UriSchemePrefix();
}
