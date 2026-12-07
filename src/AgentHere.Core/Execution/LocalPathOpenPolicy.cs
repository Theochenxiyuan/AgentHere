namespace AgentHere.Core.Execution;

/// <summary>Decides whether a clicked local file opens with its default program or is only shown in File Explorer.</summary>
public static class LocalPathOpenPolicy
{
    // Script and click-once types that the shell's own dangerous-type list does not reliably cover.
    private static readonly HashSet<string> RevealOnlyExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ps1", ".psm1", ".psd1", ".ps1xml", ".psc1", ".pssc",
        ".vbe", ".wsh", ".appref-ms", ".application", ".settingcontent-ms",
    };

    public static bool ShouldRevealInsteadOfOpen(string filePath, Func<string, bool> isDangerousExtension)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        ArgumentNullException.ThrowIfNull(isDangerousExtension);

        // Windows ignores trailing dots and spaces, so "run.exe." still launches run.exe.
        var extension = Path.GetExtension(filePath.TrimEnd('.', ' '));
        if (extension.Length <= 1)
        {
            return false;
        }

        return RevealOnlyExtensions.Contains(extension) || isDangerousExtension(extension);
    }
}
