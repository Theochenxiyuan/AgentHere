using System.IO;
using System.Text;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

internal static class UpdateStateStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static string StoreFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AgentHere",
        "update-state.json");

    public static UpdateState Load()
    {
        try
        {
            return File.Exists(StoreFilePath)
                ? UpdateState.Parse(File.ReadAllText(StoreFilePath, Utf8NoBom))
                : new UpdateState();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new UpdateState();
        }
    }

    public static void Save(UpdateState state)
    {
        try
        {
            var dir = Path.GetDirectoryName(StoreFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{StoreFilePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, state.Serialize() + Environment.NewLine, Utf8NoBom);
            File.Move(tempPath, StoreFilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLogStore.AppendTimestampedError("update-error.log", "state", exception);
        }
    }
}
