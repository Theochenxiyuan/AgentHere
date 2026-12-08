using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

/// <param name="Sequence">The text number shown on the launcher capsule; it goes into the file name so agents see the same number.</param>
/// <param name="KeepPaths">Older pasted files that pruning leaves in place, such as files history still points to.</param>
public sealed record PastedTextSaveRequest(
    string Text,
    int Sequence,
    string? WorkspaceDirectory,
    bool PreferWorkspace,
    string TempDirectory,
    DateTimeOffset Now,
    IReadOnlySet<string>? KeepPaths = null);

/// <summary>Saves pasted text too long to inline in the prompt as a <c>.txt</c> attachment.</summary>
public static partial class PastedTextStore
{
    public const string TextsFolderName = "texts";
    public const string FilePrefix = "paste-text-";

    private const string PrunePattern = FilePrefix + "*.txt";
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string DefaultTempDirectory =>
        Path.Combine(Path.GetTempPath(), "AgentHere", TextsFolderName);

    /// <summary>
    /// Writes the text into <c>&lt;workspace&gt;\.agenthere\texts</c> when preferred and writable,
    /// otherwise into <see cref="PastedTextSaveRequest.TempDirectory"/>. Returns the absolute file path.
    /// </summary>
    public static string Save(PastedTextSaveRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrEmpty(request.Text))
        {
            throw new ArgumentException("Text is empty.", nameof(request));
        }

        return PastedFileStorage.Save(
            Utf8NoBom.GetBytes(request.Text),
            TextsFolderName,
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
            ? $"{FilePrefix}{number}-{stamp}.txt"
            : $"{FilePrefix}{number}-{stamp}-{attempt}.txt";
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

    public static bool IsPastedTextFile(string? path) => TryParseSequence(path, out _);

    public static void PruneExpired(string directory, DateTimeOffset now, IReadOnlySet<string>? keepPaths = null) =>
        PastedFileStorage.PruneExpired(directory, PrunePattern, now, keepPaths);

    [GeneratedRegex(@"^paste-text-(\d{1,6})-\d{8}-\d{6}-\d{3}(?:-\d+)?\.txt$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SequenceFileNamePattern();
}
