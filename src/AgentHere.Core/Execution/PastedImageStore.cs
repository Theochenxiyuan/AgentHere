using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

/// <param name="Sequence">The image number shown on the launcher capsule; it goes into the file name so agents see the same number.</param>
/// <param name="KeepPaths">Older pasted files that pruning leaves in place, such as files history still points to.</param>
public sealed record PastedImageSaveRequest(
    byte[] PngBytes,
    int Sequence,
    string? WorkspaceDirectory,
    bool PreferWorkspace,
    string TempDirectory,
    DateTimeOffset Now,
    IReadOnlySet<string>? KeepPaths = null);

public static partial class PastedImageStore
{
    public const string WorkspaceFolderName = PastedFileStorage.WorkspaceFolderName;
    public const string ImagesFolderName = "images";
    public const string FilePrefix = "paste-";
    public static readonly TimeSpan RetentionPeriod = PastedFileStorage.RetentionPeriod;

    private const string PrunePattern = FilePrefix + "*.png";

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

        return PastedFileStorage.Save(
            request.PngBytes,
            ImagesFolderName,
            request.WorkspaceDirectory,
            request.PreferWorkspace,
            request.TempDirectory,
            request.Now,
            PrunePattern,
            attempt => BuildFileName(request.Sequence, request.Now, attempt),
            request.KeepPaths);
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

    public static void PruneExpired(string directory, DateTimeOffset now, IReadOnlySet<string>? keepPaths = null) =>
        PastedFileStorage.PruneExpired(directory, PrunePattern, now, keepPaths);
}
