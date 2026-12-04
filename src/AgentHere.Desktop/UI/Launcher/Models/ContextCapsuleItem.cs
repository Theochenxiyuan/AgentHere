namespace AgentHere.Desktop.UI.Launcher.Models;

internal enum CapsuleKind
{
    File,
    Directory,
    SelectedText,
}

internal sealed record ContextCapsuleItem(
    CapsuleKind Kind,
    string Key,
    string DisplayPath,
    string ToolTipText,
    string? FullPath,
    string? RawText)
{
    public bool IsDirectory => Kind == CapsuleKind.Directory;
    public bool IsSelectedText => Kind == CapsuleKind.SelectedText;
}
