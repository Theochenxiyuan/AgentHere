using System.Windows.Media;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal enum CapsuleKind
{
    File,
    Directory,
    SelectedText,
    Image,
    PastedText,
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
    int ImageNumber = 0,
    int TextNumber = 0,
    bool IsFileBackedText = false)
{
    public bool IsDirectory => Kind == CapsuleKind.Directory;
    public bool IsSelectedText => Kind == CapsuleKind.SelectedText;
    public bool IsImage => Kind == CapsuleKind.Image;
    public bool IsPastedText => Kind == CapsuleKind.PastedText;

    /// <summary>Capsules that end up as a selected path on submit share the activation path limit.</summary>
    public bool CountsTowardAttachmentLimit => Kind switch
    {
        CapsuleKind.SelectedText => false,
        CapsuleKind.PastedText => IsFileBackedText,
        _ => true,
    };
}
