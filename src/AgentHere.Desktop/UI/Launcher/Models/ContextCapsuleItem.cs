using System.Windows.Media;
using AgentHere.Core.Execution;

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

    public bool IsImageFile => Kind == CapsuleKind.File && ImageFileTypes.IsImagePath(FullPath);

    public bool ShowsThumbnail => IsImage || IsImageFile;

    /// <summary>Capsules that end up as a selected path on submit share the activation path limit.</summary>
    public bool CountsTowardAttachmentLimit => Kind switch
    {
        CapsuleKind.SelectedText => false,
        CapsuleKind.PastedText => IsFileBackedText,
        _ => true,
    };
}
