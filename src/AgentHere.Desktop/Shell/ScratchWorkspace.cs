using System.IO;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.Shell;

internal static class ScratchWorkspace
{
    public static string DirectoryPath { get; } = ScratchDirectory.GetDefaultPath();

    public static bool IsScratch(string? path) => DirectoryPaths.AreSame(path, DirectoryPath);

    /// <summary>Creates the scratch folder on first use; falls back to the user profile when it cannot be created.</summary>
    public static string EnsureCreated()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            return DirectoryPath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            AppLogStore.WriteLog("scratch-directory-error.log", exception.ToString());
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
    }

    public static string EnsureCreatedIfScratch(string path) =>
        IsScratch(path) ? EnsureCreated() : path;
}
