using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace AgentHere.Desktop.Shell;

internal sealed record SettingsWindowState(
    double Left,
    double Top,
    double Width,
    double Height,
    bool IsMaximized);

internal static class SettingsWindowStateStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private static string StateFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "settings-window-state.json");

    public static SettingsWindowState? Load()
    {
        try
        {
            if (!File.Exists(StateFilePath))
            {
                return null;
            }

            var json = File.ReadAllText(StateFilePath, Utf8NoBom);
            var parsed = JsonSerializer.Deserialize<SettingsWindowState>(json, JsonOptions);
            if (parsed is null ||
                !double.IsFinite(parsed.Left) ||
                !double.IsFinite(parsed.Top) ||
                !double.IsFinite(parsed.Width) ||
                !double.IsFinite(parsed.Height) ||
                parsed.Width <= 0 ||
                parsed.Height <= 0)
            {
                return null;
            }

            return parsed;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void SaveFromWindow(Window window)
    {
        try
        {
            var isMaximized = window.WindowState == WindowState.Maximized;
            var bounds = window.WindowState == WindowState.Normal
                ? new Rect(window.Left, window.Top, window.Width, window.Height)
                : window.RestoreBounds;

            if (bounds.IsEmpty ||
                !double.IsFinite(bounds.Left) ||
                !double.IsFinite(bounds.Top) ||
                !double.IsFinite(bounds.Width) ||
                !double.IsFinite(bounds.Height) ||
                bounds.Width < window.MinWidth ||
                bounds.Height < window.MinHeight)
            {
                return;
            }

            var state = new SettingsWindowState(
                Left: bounds.Left,
                Top: bounds.Top,
                Width: bounds.Width,
                Height: bounds.Height,
                IsMaximized: isMaximized);

            var directory = Path.GetDirectoryName(StateFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{StateFilePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(tempPath, json + Environment.NewLine, Utf8NoBom);
            File.Move(tempPath, StateFilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
