using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Execution;

public sealed record DesktopDeepLinkPlan(
    string DeepLinkUri,
    string NormalizedDirectory,
    string ComposedPrompt,
    bool HasPrefillPrompt);

public static class DesktopDeepLinkBuilder
{
    public const int MaxDeepLinkLength = 30_000;

    public static DesktopDeepLinkPlan Build(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(invocation);

        var appName = string.IsNullOrWhiteSpace(target.DisplayName) ? target.Id : target.DisplayName.Trim();
        var normalizedDir = NormalizeLocalDirectory(invocation.Cwd, appName);
        var composedPrompt = PromptComposer.Compose(
            normalizedDir,
            invocation.SelectedPaths,
            invocation.Prompt,
            templates,
            invocation.SelectedText,
            invocation.PastedTexts,
            invocation.AdditionalInstructions);

        var scheme = ResolveScheme(target);
        var encodedDir = Uri.EscapeDataString(normalizedDir);
        var hasPrompt = !string.IsNullOrWhiteSpace(composedPrompt);
        var encodedPrompt = hasPrompt ? Uri.EscapeDataString(composedPrompt) : string.Empty;

        string deepLinkUri;
        if (IsClaudeDesktop(target, scheme))
        {
            deepLinkUri = hasPrompt
                ? $"{scheme}://code/new?q={encodedPrompt}&folder={encodedDir}"
                : $"{scheme}://code/new?folder={encodedDir}";
        }
        else if (IsCodexDesktop(target, scheme))
        {
            deepLinkUri = hasPrompt
                ? $"{scheme}://new?prompt={encodedPrompt}&path={encodedDir}"
                : $"{scheme}://new?path={encodedDir}";
        }
        else
        {
            throw new NotSupportedException($"Unsupported desktop deep link target '{target.Id}' (scheme '{scheme}').");
        }

        if (deepLinkUri.Length > MaxDeepLinkLength)
        {
            throw new InvalidOperationException(CoreStrings.PromptTooLong);
        }

        return new DesktopDeepLinkPlan(
            DeepLinkUri: deepLinkUri,
            NormalizedDirectory: normalizedDir,
            ComposedPrompt: composedPrompt,
            HasPrefillPrompt: hasPrompt);
    }

    private static string ResolveScheme(TargetProfile target)
    {
        if (!string.IsNullOrWhiteSpace(target.ProtocolScheme))
        {
            return target.ProtocolScheme.Trim();
        }

        if (string.Equals(target.Id, "claude-desktop", StringComparison.OrdinalIgnoreCase))
        {
            return "claude";
        }

        if (string.Equals(target.Id, "chatgpt-desktop", StringComparison.OrdinalIgnoreCase))
        {
            return "codex";
        }

        throw new InvalidOperationException($"Target '{target.Id}' does not specify a protocol scheme.");
    }

    private static bool IsClaudeDesktop(TargetProfile target, string scheme) =>
        string.Equals(target.Id, "claude-desktop", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "claude", StringComparison.OrdinalIgnoreCase);

    private static bool IsCodexDesktop(TargetProfile target, string scheme) =>
        string.Equals(target.Id, "chatgpt-desktop", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "codex", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeLocalDirectory(string rawCwd, string appName)
    {
        if (string.IsNullOrWhiteSpace(rawCwd))
        {
            throw new InvalidOperationException(CoreStrings.WorkingDirectoryEmpty);
        }

        var trimmed = rawCwd.Trim();
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(CoreStrings.DesktopAppUncNotSupported(appName));
        }

        if (!IsDriveAbsolutePath(trimmed))
        {
            throw new InvalidOperationException(CoreStrings.DesktopAppLocalAbsoluteOnly(appName));
        }

        var fullPath = Path.GetFullPath(trimmed);
        var root = Path.GetPathRoot(fullPath);
        if (!string.IsNullOrEmpty(root) &&
            !string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
        {
            fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return fullPath;
    }

    private static bool IsDriveAbsolutePath(string path) =>
        path.Length >= 3 &&
        char.IsAsciiLetter(path[0]) &&
        path[1] == ':' &&
        (path[2] == '\\' || path[2] == '/');
}
