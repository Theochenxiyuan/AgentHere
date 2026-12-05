using System.Windows.Media;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal enum CapsuleKind
{
    File,
    Directory,
    SelectedText,
    Image,
}

internal sealed record ContextCapsuleItem(
    CapsuleKind Kind,
    string Key,
    string DisplayPath,
    string ToolTipText,
    string? FullPath,
    string? RawText,
    byte[]? ImagePng = null,
    ImageSource? Thumbnail = null,
    int ImageNumber = 0)
{
    public bool IsDirectory => Kind == CapsuleKind.Directory;
    public bool IsSelectedText => Kind == CapsuleKind.SelectedText;
    public bool IsImage => Kind == CapsuleKind.Image;
}
