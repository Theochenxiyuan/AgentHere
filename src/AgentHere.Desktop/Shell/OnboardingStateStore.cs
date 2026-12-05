using System.IO;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell;

internal static class OnboardingStateStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private static string StoreFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "onboarding-state.json");

    public static bool? LoadCompletedState()
    {
        try
        {
            if (!File.Exists(StoreFilePath))
            {
                return null;
            }

            var json = File.ReadAllText(StoreFilePath, Utf8NoBom);
            var state = JsonSerializer.Deserialize<OnboardingStateDocument>(json, JsonOptions);
            return state?.Completed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void MarkPending() => Save(new OnboardingStateDocument(
        Completed: false,
        CompletedAt: null,
        Version: AppVersionHelper.GetDisplayVersion()));

    public static void MarkCompleted() => Save(new OnboardingStateDocument(
        Completed: true,
        CompletedAt: DateTimeOffset.UtcNow,
        Version: AppVersionHelper.GetDisplayVersion()));

    private static void Save(OnboardingStateDocument document)
    {
        try
        {
            var dir = Path.GetDirectoryName(StoreFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{StoreFilePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(document, JsonOptions) + Environment.NewLine;
            File.WriteAllText(tempPath, json, Utf8NoBom);
            File.Move(tempPath, StoreFilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.AppendTimestampedError("onboarding-error.log", "state", exception);
        }
    }

    private sealed record OnboardingStateDocument(
        bool Completed,
        DateTimeOffset? CompletedAt,
        string? Version);
}
