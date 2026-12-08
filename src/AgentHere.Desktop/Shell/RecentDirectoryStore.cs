using System.IO;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal static class RecentDirectoryStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private static string StoreFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "recent-directories.json");

    public static IReadOnlyList<string> LoadExisting()
    {
        try
        {
            if (!File.Exists(StoreFilePath))
            {
                return [];
            }

            var json = File.ReadAllText(StoreFilePath, Utf8NoBom);
            var parsed = JsonSerializer.Deserialize<List<string>>(json, JsonOptions);
            if (parsed is null || parsed.Count == 0)
            {
                return [];
            }

            var list = new List<string>(parsed.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in parsed)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                try
                {
                    var normalized = WorkingDirectoryResolver.NormalizeDirectoryPath(raw);
                    if (Path.IsPathFullyQualified(normalized) &&
                        Directory.Exists(normalized) &&
                        seen.Add(normalized))
                    {
                        list.Add(normalized);
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }

            return list;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static void Record(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            var normalized = WorkingDirectoryResolver.NormalizeDirectoryPath(directory);
            if (!Path.IsPathFullyQualified(normalized) || !Directory.Exists(normalized))
            {
                return;
            }

            var existing = LoadExisting();
            var updated = WorkingDirectoryResolver.UpdateRecentDirectories(existing, normalized);
            Save(updated);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException)
        {
        }
    }

    public static void Remove(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            var existing = LoadExisting();
            var updated = existing.Where(item => !DirectoryPaths.AreSame(item, directory)).ToArray();
            if (updated.Length != existing.Count)
            {
                Save(updated);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static bool Clear()
    {
        try
        {
            if (File.Exists(StoreFilePath))
            {
                File.Delete(StoreFilePath);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.WriteLog("recent-directories-error.log", exception.ToString());
            return false;
        }
    }

    private static void Save(IReadOnlyList<string> directories)
    {
        var dir = Path.GetDirectoryName(StoreFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{StoreFilePath}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(directories, JsonOptions);
        File.WriteAllText(tempPath, json + Environment.NewLine, Utf8NoBom);
        File.Move(tempPath, StoreFilePath, overwrite: true);
    }
}
