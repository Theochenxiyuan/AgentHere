using System.Text;

namespace AgentHere.Core.History;

/// <summary>
/// Keeps the saved result text of history entries as one UTF-8 file per entry id, apart from <c>prompt-history.json</c>
/// so the history file stays small even though a result can reach the 1 MB output cap.
/// </summary>
public sealed class PromptHistoryOutputFiles
{
    public const string DirectoryName = "prompt-history-outputs";
    private const string Extension = ".md";
    private const int MaxIdLength = 64;

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public PromptHistoryOutputFiles(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        DirectoryPath = Path.GetFullPath(directoryPath);
    }

    public string DirectoryPath { get; }

    /// <summary>Entry ids become file names, so only plain ASCII letters and digits are accepted.</summary>
    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= MaxIdLength && id.All(char.IsAsciiLetterOrDigit);

    public void Write(string id, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var path = GetPath(id);
        Directory.CreateDirectory(DirectoryPath);
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, text, Utf8NoBom);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    public string? TryRead(string id)
    {
        if (!IsValidId(id))
        {
            return null;
        }

        try
        {
            var path = GetPath(id);
            return File.Exists(path) ? File.ReadAllText(path, Utf8NoBom) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes every file in the folder except the results of <paramref name="keepIds"/>, including leftovers of
    /// interrupted writes. Returns one message per file that could not be deleted.
    /// </summary>
    public IReadOnlyList<string> DeleteAllExcept(IEnumerable<string> keepIds)
    {
        ArgumentNullException.ThrowIfNull(keepIds);
        if (!Directory.Exists(DirectoryPath))
        {
            return [];
        }

        var keep = new HashSet<string>(keepIds.Where(IsValidId), StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        foreach (var file in Directory.EnumerateFiles(DirectoryPath))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && keep.Contains(name[..^Extension.Length]))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failures.Add($"Failed to delete {file}: {exception.Message}");
            }
        }

        return failures;
    }

    private string GetPath(string id)
    {
        if (!IsValidId(id))
        {
            throw new ArgumentException($"Invalid history entry id: {id}", nameof(id));
        }

        return Path.Combine(DirectoryPath, id + Extension);
    }
}
