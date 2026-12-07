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
    PendingImage,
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
    bool IsFileBackedText = false,
    string? ImageFingerprint = null)
{
    public bool IsDirectory => Kind == CapsuleKind.Directory;
    public bool IsSelectedText => Kind == CapsuleKind.SelectedText;
    public bool IsImage => Kind == CapsuleKind.Image;
    public bool IsPastedText => Kind == CapsuleKind.PastedText;

    /// <summary>A clipboard image offered for attaching; it is never sent until the user accepts it.</summary>
    public bool IsPendingImage => Kind == CapsuleKind.PendingImage;

    public bool HasPendingThumbnail => IsPendingImage && Thumbnail is not null;

    public bool IsImageFile => Kind == CapsuleKind.File && ImageFileTypes.IsImagePath(FullPath);

    public bool ShowsThumbnail => IsImage || IsPendingImage || IsImageFile;

    /// <summary>Capsules that end up as a selected path on submit share the activation path limit.</summary>
    public bool CountsTowardAttachmentLimit => Kind switch
    {
        CapsuleKind.SelectedText => false,
        CapsuleKind.PendingImage => false,
        CapsuleKind.PastedText => IsFileBackedText,
        _ => true,
    };
}
