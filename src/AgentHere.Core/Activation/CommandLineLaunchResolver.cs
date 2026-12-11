using AgentHere.Core.Config;

namespace AgentHere.Core.Activation;

/// <param name="WorkingDirectory">Folder to open in; <c>null</c> lets Quick Launch fall back to the default folder or Scratch.</param>
/// <param name="SelectedPaths">Attachments, capped at <see cref="ExplorerActivationProtocol.MaximumSelectedPathCount"/>.</param>
/// <param name="TotalSelectedCount">Number of attachments found before the cap.</param>
public sealed record CommandLineLaunchPlan(
    string? WorkingDirectory,
    IReadOnlyList<string> SelectedPaths,
    int TotalSelectedCount,
    LaunchPrefill? Prefill);

public static class CommandLineLaunchResolver
{
    /// <summary>
    /// Resolves paths against the caller's current folder and keeps only the ones that exist.
    /// A lone folder becomes the working folder, like a single folder selected in File Explorer.
    /// With attachments, the working folder is <c>--dir</c>, else the caller's current folder when it contains every
    /// attachment and is not an ambient launch folder (System32, the install folder, the user profile...), else the
    /// attachments' closest shared parent folder.
    /// </summary>
    public static CommandLineLaunchPlan Resolve(
        CommandLineLaunchOptions options,
        string? processCurrentDirectory,
        IEnumerable<string?>? ambientDirectories,
        Func<string, bool>? directoryExists = null,
        Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var isDirectory = directoryExists ?? Directory.Exists;
        var isFile = fileExists ?? File.Exists;
        var ambient = ambientDirectories?.ToArray() ?? [];
        var missing = new List<string>();

        string? explicitDirectory = null;
        if (options.Directory is not null)
        {
            explicitDirectory = TryResolvePath(options.Directory, processCurrentDirectory);
            if (explicitDirectory is null || !isDirectory(explicitDirectory))
            {
                explicitDirectory = null;
                missing.Add(options.Directory);
            }
        }

        var existing = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in options.Paths)
        {
            var fullPath = TryResolvePath(raw, processCurrentDirectory);
            if (fullPath is null || !(isFile(fullPath) || isDirectory(fullPath)))
            {
                missing.Add(raw);
                continue;
            }

            if (seen.Add(fullPath))
            {
                existing.Add(fullPath);
            }
        }

        string? workingDirectory;
        IReadOnlyList<string> selected = [];
        if (existing.Count == 1 && isDirectory(existing[0]))
        {
            workingDirectory = existing[0];
        }
        else if (existing.Count > 0)
        {
            workingDirectory = explicitDirectory
                ?? FindContainingCurrentDirectory(existing, processCurrentDirectory, ambient, isDirectory)
                ?? FindSharedParent(existing);
            selected = existing;
        }
        else
        {
            workingDirectory = options.Directory is not null
                ? explicitDirectory
                : WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
                    explicitDirectoryArgument: null,
                    processCurrentDirectory,
                    ambient,
                    isDirectory);
        }

        var capped = selected.Take(ExplorerActivationProtocol.MaximumSelectedPathCount).ToArray();
        var prefill = new LaunchPrefill(
            Prompt: Sanitize(options.Prompt, LaunchPrefill.MaxPromptLength, keepLineBreaks: true),
            Target: Sanitize(options.Target, LaunchPrefill.MaxNameLength),
            Template: Sanitize(options.Template, LaunchPrefill.MaxNameLength),
            MissingPathCount: missing.Count,
            FirstMissingPath: missing.Count > 0 ? Sanitize(missing[0], LaunchPrefill.MaxMissingPathLength) : null);

        return new CommandLineLaunchPlan(
            workingDirectory,
            capped,
            selected.Count,
            prefill.IsEmpty ? null : prefill);
    }

    /// <summary>Builds the activation request a command-line launch sends to the running instance.</summary>
    public static ExplorerActivationRequest CreateRequest(CommandLineLaunchPlan plan, string fallbackDirectory)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(fallbackDirectory);

        var hasDirectory = !string.IsNullOrWhiteSpace(plan.WorkingDirectory);
        return new ExplorerActivationRequest(
            ProtocolVersion: ExplorerActivationProtocol.Version,
            RequestId: Guid.NewGuid(),
            WorkingDirectory: hasDirectory ? plan.WorkingDirectory! : fallbackDirectory,
            SelectedPaths: plan.SelectedPaths,
            CursorPosition: null,
            ExplorerWindowHandle: 0,
            InvocationKind: hasDirectory ? QuickLaunchInvocationKinds.QuickLaunch : QuickLaunchInvocationKinds.Fallback,
            Timestamp: DateTimeOffset.UtcNow,
            TotalSelectedCount: plan.TotalSelectedCount > plan.SelectedPaths.Count ? plan.TotalSelectedCount : null,
            Prefill: plan.Prefill);
    }

    private static string? TryResolvePath(string raw, string? baseDirectory)
    {
        try
        {
            var candidate = Path.IsPathFullyQualified(raw)
                ? raw
                : !string.IsNullOrWhiteSpace(baseDirectory)
                    ? Path.GetFullPath(raw, baseDirectory)
                    : Path.GetFullPath(raw);
            return WorkingDirectoryResolver.NormalizeDirectoryPath(candidate);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string? FindContainingCurrentDirectory(
        IReadOnlyList<string> paths,
        string? processCurrentDirectory,
        IEnumerable<string?> ambientDirectories,
        Func<string, bool> isDirectory)
    {
        var current = WorkingDirectoryResolver.ResolveDirectLaunchDirectory(
            explicitDirectoryArgument: null,
            processCurrentDirectory,
            ambientDirectories,
            isDirectory);
        return current is not null && paths.All(path => IsSameOrUnder(path, current))
            ? current
            : null;
    }

    private static string FindSharedParent(IReadOnlyList<string> paths)
    {
        var parents = paths.Select(path => Path.GetDirectoryName(path) ?? path).ToArray();
        string? shared = parents[0];
        foreach (var parent in parents.Skip(1))
        {
            while (shared is not null && !IsSameOrUnder(parent, shared))
            {
                shared = Path.GetDirectoryName(shared);
            }
        }

        // Unrelated folders only meet at a drive root (or nowhere); use the first item's folder instead.
        var allSameParent = parents.All(parent => string.Equals(parent, parents[0], StringComparison.OrdinalIgnoreCase));
        if (shared is null || (!allSameParent && IsRoot(shared)))
        {
            return parents[0];
        }

        return shared;
    }

    private static bool IsSameOrUnder(string path, string directory)
    {
        if (string.Equals(path, directory, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = Path.EndsInDirectorySeparator(directory)
            ? directory
            : directory + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsRoot(string path) =>
        string.Equals(Path.GetPathRoot(path), path, StringComparison.OrdinalIgnoreCase);

    // Keeps command-line text within what the activation validator accepts.
    private static string? Sanitize(string? value, int maxLength, bool keepLineBreaks = false)
    {
        if (value is null)
        {
            return null;
        }

        var cleaned = new string(value
            .Where(ch => !char.IsControl(ch) || (keepLineBreaks && ch is '\r' or '\n' or '\t'))
            .ToArray()).Trim();
        if (cleaned.Length > maxLength)
        {
            cleaned = cleaned[..maxLength];
        }

        return cleaned.Length == 0 ? null : cleaned;
    }
}
