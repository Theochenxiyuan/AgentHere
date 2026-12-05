using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentHere.Core.History;

public sealed record PromptHistoryLoadResult(IReadOnlyList<PromptHistoryEntry> Entries, string? Error);

/// <summary>Reads and atomically writes <c>prompt-history.json</c>; unreadable files load as an empty history.</summary>
public sealed class PromptHistoryFile
{
    public const string FileName = "prompt-history.json";
    private const int CurrentVersion = 1;

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public PromptHistoryFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public static string GetDefaultPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AgentHere",
            FileName);

    public PromptHistoryLoadResult Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new PromptHistoryLoadResult([], null);
            }

            var json = File.ReadAllText(FilePath, Utf8NoBom);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new PromptHistoryLoadResult([], null);
            }

            var document = JsonSerializer.Deserialize<PromptHistoryDocument>(json, JsonOptions);
            return new PromptHistoryLoadResult(PromptHistoryOperations.Normalize(document?.Entries), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new PromptHistoryLoadResult([], $"Failed to read {FilePath}: {exception}");
        }
    }

    public void Save(IReadOnlyList<PromptHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var document = new PromptHistoryDocument
        {
            Version = CurrentVersion,
            Entries = [.. entries],
        };
        var tempPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(document, JsonOptions) + Environment.NewLine, Utf8NoBom);
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private sealed class PromptHistoryDocument
    {
        public int Version { get; set; } = CurrentVersion;
        public List<PromptHistoryEntry?>? Entries { get; set; }
    }
}
