namespace AgentHere.Core.Execution;

public static class ImageFileTypes
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".gif",
        ".webp",
        ".bmp",
    };

    public static bool IsImagePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Extensions.Contains(Path.GetExtension(path.Trim()));

    /// <summary>
    /// Images are always referenced by full path: some agents (for example Codex's view_image)
    /// only open an image when the user gives its absolute path.
    /// </summary>
    public static string ToAbsolutePath(string? cwd, string path)
    {
        var trimmed = path.Trim();
        if (Path.IsPathRooted(trimmed) || string.IsNullOrWhiteSpace(cwd) || !Path.IsPathRooted(cwd))
        {
            return Path.GetFullPath(trimmed);
        }

        return Path.GetFullPath(trimmed, cwd);
    }
}
