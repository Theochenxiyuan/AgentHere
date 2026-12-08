namespace AgentHere.Core.Execution;

/// <summary>
/// File handling shared by content pasted into the launcher (images and long text):
/// a hidden, self-ignoring <c>&lt;workspace&gt;\.agenthere\&lt;subfolder&gt;</c> with a temp-folder fallback, unique names, and pruning.
/// </summary>
internal static class PastedFileStorage
{
    public const string WorkspaceFolderName = ".agenthere";
    public static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(7);

    public static string Save(
        byte[] content,
        string subfolder,
        string? workspaceDirectory,
        bool preferWorkspace,
        string tempDirectory,
        DateTimeOffset now,
        string prunePattern,
        Func<int, string> buildFileName,
        IReadOnlySet<string>? keepPaths = null)
    {
        if (preferWorkspace &&
            !string.IsNullOrWhiteSpace(workspaceDirectory) &&
            Directory.Exists(workspaceDirectory))
        {
            try
            {
                var workspaceTarget = EnsureWorkspaceSubdirectory(workspaceDirectory, subfolder);
                return WriteAndPrune(workspaceTarget, content, now, prunePattern, buildFileName, keepPaths);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Read-only or protected folders (drive roots, system folders) fall back to the temp location.
            }
        }

        Directory.CreateDirectory(tempDirectory);
        return WriteAndPrune(tempDirectory, content, now, prunePattern, buildFileName, keepPaths);
    }

    /// <param name="keepPaths">Absolute paths (case-insensitive) that stay regardless of age, such as files history still points to.</param>
    public static void PruneExpired(string directory, string pattern, DateTimeOffset now, IReadOnlySet<string>? keepPaths = null)
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(directory, pattern);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        var cutoff = now.UtcDateTime - RetentionPeriod;
        foreach (var file in files)
        {
            try
            {
                if (keepPaths is not null && keepPaths.Contains(Path.GetFullPath(file)))
                {
                    continue;
                }

                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Files still open in an agent are retried on the next save.
            }
        }
    }

    private static string EnsureWorkspaceSubdirectory(string workspaceDirectory, string subfolder)
    {
        var root = Path.Combine(workspaceDirectory, WorkspaceFolderName);
        var createdRoot = !Directory.Exists(root);
        Directory.CreateDirectory(root);
        if (createdRoot)
        {
            TryMarkHidden(root);
        }

        // A self-ignoring folder keeps pasted content out of git without touching the user's own .gitignore.
        var gitIgnorePath = Path.Combine(root, ".gitignore");
        if (!File.Exists(gitIgnorePath))
        {
            File.WriteAllText(gitIgnorePath, "*\n");
        }

        var target = Path.Combine(root, subfolder);
        Directory.CreateDirectory(target);
        return target;
    }

    private static string WriteAndPrune(
        string directory,
        byte[] content,
        DateTimeOffset now,
        string prunePattern,
        Func<int, string> buildFileName,
        IReadOnlySet<string>? keepPaths)
    {
        PruneExpired(directory, prunePattern, now, keepPaths);

        for (var attempt = 1; ; attempt++)
        {
            var path = Path.Combine(directory, buildFileName(attempt));
            try
            {
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                stream.Write(content);
                return Path.GetFullPath(path);
            }
            catch (IOException) when (File.Exists(path) && attempt < 100)
            {
            }
        }
    }

    private static void TryMarkHidden(string directory)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var info = new DirectoryInfo(directory);
            info.Attributes |= FileAttributes.Hidden;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
