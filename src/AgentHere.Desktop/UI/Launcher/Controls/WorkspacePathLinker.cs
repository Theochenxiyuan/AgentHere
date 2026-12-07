using System.IO;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.UI.Launcher.Controls;

internal sealed record ResolvedLocalPath(string FullPath, bool IsDirectory);

/// <summary>
/// Turns path-like inline code and link targets of one inline run into existing workspace files or folders.
/// Existence checks are cached for the whole run because streaming output re-renders the document repeatedly.
/// </summary>
internal sealed class WorkspacePathLinker
{
    private const int MaxCacheEntries = 4096;

    private readonly string? _root;
    private readonly Dictionary<string, ResolvedLocalPath?> _cache = new(StringComparer.Ordinal);

    public WorkspacePathLinker(string? workspaceRoot)
    {
        var root = WorkspacePathMatcher.NormalizeWorkspaceRoot(workspaceRoot);
        _root = root is not null && !IsNetworkDrive(root) ? root : null;
    }

    public ResolvedLocalPath? ResolveCodeText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : Resolve(text);

    public ResolvedLocalPath? ResolveLinkTarget(string? url)
    {
        foreach (var candidate in WorkspacePathMatcher.GetLinkTargetCandidates(url))
        {
            if (Resolve(candidate) is { } resolved)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>Drops cached misses so files the agent created during the run link on the final render.</summary>
    public bool ForgetMissing()
    {
        var missing = _cache.Where(pair => pair.Value is null).Select(pair => pair.Key).ToList();
        foreach (var key in missing)
        {
            _cache.Remove(key);
        }

        return missing.Count > 0;
    }

    private ResolvedLocalPath? Resolve(string candidate)
    {
        if (_root is null)
        {
            return null;
        }

        if (_cache.TryGetValue(candidate, out var cached))
        {
            return cached;
        }

        var resolved = Probe(WorkspacePathMatcher.TryResolve(candidate, _root));
        if (_cache.Count >= MaxCacheEntries)
        {
            _cache.Clear();
        }

        _cache[candidate] = resolved;
        return resolved;
    }

    private static ResolvedLocalPath? Probe(string? fullPath)
    {
        if (fullPath is null)
        {
            return null;
        }

        if (Directory.Exists(fullPath))
        {
            return new ResolvedLocalPath(fullPath, IsDirectory: true);
        }

        return File.Exists(fullPath) ? new ResolvedLocalPath(fullPath, IsDirectory: false) : null;
    }

    private static bool IsNetworkDrive(string root)
    {
        try
        {
            var driveRoot = Path.GetPathRoot(root);
            return string.IsNullOrEmpty(driveRoot) || new DriveInfo(driveRoot).DriveType == DriveType.Network;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
