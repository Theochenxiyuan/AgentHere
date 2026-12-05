using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

/// <param name="Sequence">The image number shown on the launcher capsule; it goes into the file name so agents see the same number.</param>
public sealed record PastedImageSaveRequest(
    byte[] PngBytes,
    int Sequence,
    string? WorkspaceDirectory,
    bool PreferWorkspace,
    string TempDirectory,
    DateTimeOffset Now);

public static partial class PastedImageStore
{
    public const string WorkspaceFolderName = ".agenthere";
    public const string ImagesFolderName = "images";
    public const string FilePrefix = "paste-";
    public static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(7);

    public static string DefaultTempDirectory =>
        Path.Combine(Path.GetTempPath(), "AgentHere", ImagesFolderName);

    /// <summary>
    /// Writes the image into <c>&lt;workspace&gt;\.agenthere\images</c> when preferred and writable,
    /// otherwise into <see cref="PastedImageSaveRequest.TempDirectory"/>. Returns the absolute file path.
    /// </summary>
    public static string Save(PastedImageSaveRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PngBytes is not { Length: > 0 })
        {
            throw new ArgumentException("Image data is empty.", nameof(request));
        }

        if (request.PreferWorkspace &&
            !string.IsNullOrWhiteSpace(request.WorkspaceDirectory) &&
            Directory.Exists(request.WorkspaceDirectory))
        {
            try
            {
                var workspaceImages = EnsureWorkspaceImagesDirectory(request.WorkspaceDirectory);
                return WriteAndPrune(workspaceImages, request);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Read-only or protected folders (drive roots, system folders) fall back to the temp location.
            }
        }

        Directory.CreateDirectory(request.TempDirectory);
        return WriteAndPrune(request.TempDirectory, request);
    }

    public static string BuildFileName(int sequence, DateTimeOffset now, int attempt)
    {
        var stamp = now.LocalDateTime.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var number = Math.Max(1, sequence).ToString(CultureInfo.InvariantCulture);
        return attempt <= 1
            ? $"{FilePrefix}{number}-{stamp}.png"
            : $"{FilePrefix}{number}-{stamp}-{attempt}.png";
    }

    /// <summary>Reads the capsule number back from a file written by <see cref="Save"/>.</summary>
    public static bool TryParseSequence(string? path, out int sequence)
    {
        sequence = 0;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var match = SequenceFileNamePattern().Match(Path.GetFileName(path.Trim()));
        return match.Success &&
            int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out sequence) &&
            sequence > 0;
    }

    [GeneratedRegex(@"^paste-(\d{1,6})-\d{8}-\d{6}-\d{3}(?:-\d+)?\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SequenceFileNamePattern();

    public static void PruneExpired(string directory, DateTimeOffset now)
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(directory, FilePrefix + "*.png");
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

    private static string EnsureWorkspaceImagesDirectory(string workspaceDirectory)
    {
        var root = Path.Combine(workspaceDirectory, WorkspaceFolderName);
        var createdRoot = !Directory.Exists(root);
        Directory.CreateDirectory(root);
        if (createdRoot)
        {
            TryMarkHidden(root);
        }

        // A self-ignoring folder keeps pasted images out of git without touching the user's own .gitignore.
        var gitIgnorePath = Path.Combine(root, ".gitignore");
        if (!File.Exists(gitIgnorePath))
        {
            File.WriteAllText(gitIgnorePath, "*\n");
        }

        var images = Path.Combine(root, ImagesFolderName);
        Directory.CreateDirectory(images);
        return images;
    }

    private static string WriteAndPrune(string directory, PastedImageSaveRequest request)
    {
        PruneExpired(directory, request.Now);

        for (var attempt = 1; ; attempt++)
        {
            var path = Path.Combine(directory, BuildFileName(request.Sequence, request.Now, attempt));
            try
            {
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                stream.Write(request.PngBytes);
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
