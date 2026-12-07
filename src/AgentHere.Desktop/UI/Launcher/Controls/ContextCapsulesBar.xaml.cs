using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows;
using System.Windows.Input;
using AgentHere.Core.Activation;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

internal readonly record struct AppendDroppedPathsResult(bool HasCandidates, int? TruncatedAttemptedTotal);

public partial class ContextCapsulesBar : System.Windows.Controls.UserControl
{
    private const string SelectedTextCapsuleKey = "::selected-text::";
    private const string PendingImageCapsuleKey = "::pending-image::";

    private readonly ObservableCollection<ContextCapsuleItem> _capsules = [];
    private LauncherPopupCoordinator.PopupHandle? _pastedTextPopup;
    private string? _previewCapsuleKey;
    private ClipboardImage? _pendingImage;

    public ContextCapsulesBar()
    {
        InitializeComponent();
        SelectedCapsulesItems.ItemsSource = _capsules;
        PastedTextPreviewContent.ExpandRequested += OnPastedTextExpandRequested;
        PastedTextPreviewContent.RemoveRequested += OnPastedTextRemoveRequested;
    }

    internal event Action? CapsulesChanged;
    internal event Action? FocusPromptRequested;

    /// <summary>Raised with the text of a pasted-text capsule the user moved back into the prompt box.</summary>
    internal event Action<string>? PastedTextExpandRequested;

    internal event Action? PendingImageAcceptRequested;

    /// <summary>Raised with the fingerprint of a pending clipboard image the user dismissed.</summary>
    internal event Action<string>? PendingImageDismissed;

    /// <summary>Capsules that are sent with the prompt; a pending clipboard image is not one of them.</summary>
    internal bool HasCapsules => _capsules.Any(c => !c.IsPendingImage);

    private int AttachmentCount => _capsules.Count(c => c.CountsTowardAttachmentLimit);

    internal void RegisterPopups(LauncherPopupCoordinator popupCoordinator)
    {
        _pastedTextPopup = popupCoordinator.Register(PastedTextPopup, PastedTextPopupShadowEffect);
    }

    internal string[] GetSelectedFilePaths() =>
        _capsules
            .Where(c => !c.IsSelectedText && !string.IsNullOrWhiteSpace(c.FullPath))
            .Select(c => c.FullPath!)
            .ToArray();

    /// <summary>
    /// Returns every attached path in capsule order, saving pasted images and file-backed texts first.
    /// Each saved item turns into a regular file capsule, so a failure midway never saves the same item twice.
    /// </summary>
    internal string[] ResolveSelectedPaths(
        string workingDirectory,
        bool isUnboundWorkspace,
        Func<byte[], int, string> saveImage,
        Func<string, int, string> saveText)
    {
        for (var i = 0; i < _capsules.Count; i++)
        {
            var capsule = _capsules[i];
            string? savedPath = null;
            if (capsule.IsImage && capsule.ImagePng is not null)
            {
                savedPath = saveImage(capsule.ImagePng, capsule.ImageNumber);
            }
            else if (capsule is { IsPastedText: true, IsFileBackedText: true, RawText: not null })
            {
                savedPath = saveText(capsule.RawText, capsule.TextNumber);
            }

            if (savedPath is not null)
            {
                _capsules[i] = CreatePathCapsule(savedPath, workingDirectory, isUnboundWorkspace);
            }
        }

        return GetSelectedFilePaths();
    }

    /// <summary>Pasted texts that go inline into the prompt; file-backed ones are returned by <see cref="ResolveSelectedPaths"/>.</summary>
    internal PastedTextSnippet[] GetPastedTexts() =>
        _capsules
            .Where(c => c is { IsPastedText: true, IsFileBackedText: false, RawText: not null })
            .Select(c => new PastedTextSnippet(c.TextNumber, c.RawText!))
            .ToArray();

    internal bool TryAddPastedImage(ClipboardImage image)
    {
        if (AttachmentCount >= ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            return false;
        }

        AddCapsule(CreateImageCapsule(image, PasteNumbering.NextFree(UsedImageNumbers())));
        UpdateVisibility();
        return true;
    }

    /// <summary>Shows a clipboard image the user can attach with a click, replacing an earlier one.</summary>
    internal void ShowPendingImage(ClipboardImage image, string fingerprint)
    {
        var capsule = new ContextCapsuleItem(
            Kind: CapsuleKind.PendingImage,
            Key: PendingImageCapsuleKey,
            DisplayPath: Loc.Get("Str_Launcher_PendingImageCapsuleLabel"),
            ToolTipText: Loc.Format("Str_Launcher_PendingImageToolTip", image.PixelWidth, image.PixelHeight),
            FullPath: null,
            RawText: null,
            Thumbnail: image.Thumbnail,
            ImageFingerprint: fingerprint);
        var index = IndexOfPendingImage();
        if (index >= 0)
        {
            _capsules[index] = capsule;
        }
        else
        {
            _capsules.Add(capsule);
        }

        _pendingImage = image;
        UpdateVisibility();
    }

    /// <summary>Turns the pending clipboard image into a regular image capsule in its place.</summary>
    /// <returns>False when there is no pending image or the attachment limit is reached.</returns>
    internal bool TryAcceptPendingImage([NotNullWhen(true)] out string? fingerprint)
    {
        fingerprint = null;
        var index = IndexOfPendingImage();
        if (index < 0 || _pendingImage is null ||
            AttachmentCount >= ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            return false;
        }

        fingerprint = _capsules[index].ImageFingerprint ?? string.Empty;
        _capsules[index] = CreateImageCapsule(_pendingImage, PasteNumbering.NextFree(UsedImageNumbers()));
        _pendingImage = null;
        UpdateVisibility();
        return true;
    }

    /// <summary>Removes the pending clipboard image, or only the one with <paramref name="fingerprint"/> when given.</summary>
    internal void RemovePendingImage(string? fingerprint = null)
    {
        var index = IndexOfPendingImage();
        if (index < 0 ||
            (fingerprint is not null && !string.Equals(_capsules[index].ImageFingerprint, fingerprint, StringComparison.Ordinal)))
        {
            return;
        }

        _capsules.RemoveAt(index);
        _pendingImage = null;
        UpdateVisibility();
    }

    /// <summary>Adds a pasted-text capsule. Returns false when the text needs a file and the attachment limit is reached.</summary>
    internal bool TryAddPastedText(string text)
    {
        var normalized = PastedTextPolicy.Normalize(text);
        if (PastedTextPolicy.RequiresFile(normalized) &&
            AttachmentCount >= ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            return false;
        }

        AddCapsule(CreatePastedTextCapsule(PasteNumbering.NextFree(UsedTextNumbers()), normalized));
        UpdateVisibility();
        return true;
    }

    /// <summary>Brings back inline pasted texts from a failed launch or a history entry, keeping their numbers.</summary>
    internal void RestorePastedTexts(IReadOnlyList<PastedTextSnippet>? snippets)
    {
        if (snippets is not { Count: > 0 })
        {
            return;
        }

        foreach (var snippet in snippets.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Number))
        {
            var used = UsedTextNumbers();
            var number = snippet.Number > 0 && !used.Contains(snippet.Number)
                ? snippet.Number
                : PasteNumbering.NextFree(used);
            AddCapsule(CreatePastedTextCapsule(number, PastedTextPolicy.Normalize(snippet.Text)));
        }

        UpdateVisibility();
    }

    internal string? GetSelectedText() =>
        _capsules.FirstOrDefault(c => c.IsSelectedText)?.RawText;

    internal void ResetFromPaths(string cwd, IReadOnlyList<string> selectedPaths)
    {
        _pastedTextPopup?.Close();
        _capsules.Clear();
        _pendingImage = null;
        foreach (var path in selectedPaths)
        {
            var isDir = Directory.Exists(path);
            var display = ContextSelectionNormalizer.ToContextDisplayPath(cwd, path);
            _capsules.Add(new ContextCapsuleItem(
                Kind: isDir ? CapsuleKind.Directory : CapsuleKind.File,
                Key: path,
                DisplayPath: isDir ? display + "\\" : display,
                ToolTipText: path,
                FullPath: path,
                RawText: null));
        }

        UpdateVisibility();
    }

    internal void InsertOrReplaceSelectedText(CapturedSelectionText captured)
    {
        var existingIndex = -1;
        for (var i = 0; i < _capsules.Count; i++)
        {
            if (_capsules[i].IsSelectedText)
            {
                existingIndex = i;
                break;
            }
        }

        var display = Loc.Format("Str_Launcher_SelectedTextCapsuleLabel", captured.LineCount, captured.ClampedLength);
        var capsule = new ContextCapsuleItem(
            Kind: CapsuleKind.SelectedText,
            Key: SelectedTextCapsuleKey,
            DisplayPath: display,
            ToolTipText: captured.PreviewText,
            FullPath: null,
            RawText: captured.Text);

        if (existingIndex >= 0)
        {
            _capsules[existingIndex] = capsule;
        }
        else
        {
            _capsules.Insert(0, capsule);
        }

        UpdateVisibility();
    }

    internal AppendDroppedPathsResult AppendDroppedPaths(
        IEnumerable<string> droppedPaths,
        string workingDirectory,
        bool isUnboundWorkspace)
    {
        var existing = new HashSet<string>(
            _capsules
                .Where(c => !c.IsSelectedText && !string.IsNullOrWhiteSpace(c.FullPath))
                .Select(c => c.FullPath!),
            StringComparer.OrdinalIgnoreCase);
        var normalizedCwd = NormalizeLocalPath(workingDirectory);

        var candidates = new List<string>();
        foreach (var raw in droppedPaths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            string normalized;
            try
            {
                normalized = NormalizeLocalPath(raw);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!File.Exists(normalized) && !Directory.Exists(normalized))
            {
                continue;
            }

            if (!isUnboundWorkspace && string.Equals(normalized, normalizedCwd, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (existing.Add(normalized))
            {
                candidates.Add(normalized);
            }
        }

        if (candidates.Count == 0)
        {
            return new AppendDroppedPathsResult(HasCandidates: false, TruncatedAttemptedTotal: null);
        }

        var currentFileCount = AttachmentCount;
        var availableSlots = Math.Max(0, ExplorerActivationProtocol.MaximumSelectedPathCount - currentFileCount);
        var toAdd = candidates.Take(availableSlots).ToList();

        foreach (var path in toAdd)
        {
            AddCapsule(CreatePathCapsule(path, workingDirectory, isUnboundWorkspace: false));
        }

        UpdateVisibility();

        int? truncatedTotal = candidates.Count > availableSlots
            ? currentFileCount + candidates.Count
            : null;
        return new AppendDroppedPathsResult(HasCandidates: true, TruncatedAttemptedTotal: truncatedTotal);
    }

    internal void RefreshLocalizedText()
    {
        for (var i = 0; i < _capsules.Count; i++)
        {
            var capsule = _capsules[i];
            if (capsule.IsPendingImage && _pendingImage is not null)
            {
                _capsules[i] = capsule with
                {
                    DisplayPath = Loc.Get("Str_Launcher_PendingImageCapsuleLabel"),
                    ToolTipText = Loc.Format("Str_Launcher_PendingImageToolTip", _pendingImage.PixelWidth, _pendingImage.PixelHeight),
                };
            }
            else if (capsule.IsImage)
            {
                _capsules[i] = capsule with
                {
                    DisplayPath = Loc.Format("Str_Launcher_PastedImageCapsuleLabel", capsule.ImageNumber),
                };
            }
            else if (capsule.IsPastedText && capsule.RawText is not null)
            {
                _capsules[i] = capsule with
                {
                    DisplayPath = Loc.Format("Str_Launcher_PastedTextCapsuleLabel", capsule.TextNumber, PastedTextPolicy.CountLines(capsule.RawText)),
                };
            }
        }
    }

    internal void RefreshFileDisplayPaths(string workingDirectory, bool isUnboundWorkspace)
    {
        for (var i = 0; i < _capsules.Count; i++)
        {
            var capsule = _capsules[i];
            if (capsule.IsSelectedText || string.IsNullOrWhiteSpace(capsule.FullPath))
            {
                continue;
            }

            var display = isUnboundWorkspace
                ? capsule.FullPath
                : ContextSelectionNormalizer.ToContextDisplayPath(workingDirectory, capsule.FullPath);
            _capsules[i] = capsule with
            {
                DisplayPath = capsule.IsDirectory ? display + "\\" : display,
            };
        }
    }

    internal void RemoveMatchingDirectory(string normalizedDirectory)
    {
        for (var i = _capsules.Count - 1; i >= 0; i--)
        {
            var item = _capsules[i];
            if (!item.IsSelectedText &&
                !string.IsNullOrWhiteSpace(item.FullPath) &&
                string.Equals(item.FullPath, normalizedDirectory, StringComparison.OrdinalIgnoreCase))
            {
                _capsules.RemoveAt(i);
            }
        }

        UpdateVisibility();
    }

    private IEnumerable<int> UsedImageNumbers() =>
        _capsules.Select(c => c.IsImage
            ? c.ImageNumber
            : PastedImageStore.TryParseSequence(c.FullPath, out var sequence) ? sequence : 0);

    private IEnumerable<int> UsedTextNumbers() =>
        _capsules.Select(c => c.IsPastedText
            ? c.TextNumber
            : PastedTextStore.TryParseSequence(c.FullPath, out var sequence) ? sequence : 0);

    private static ContextCapsuleItem CreateImageCapsule(ClipboardImage image, int number) => new(
        Kind: CapsuleKind.Image,
        Key: $"::image::{number}",
        DisplayPath: Loc.Format("Str_Launcher_PastedImageCapsuleLabel", number),
        ToolTipText: $"{image.PixelWidth}×{image.PixelHeight}",
        FullPath: null,
        RawText: null,
        ImagePng: image.PngBytes,
        Thumbnail: image.Thumbnail,
        ImageNumber: number);

    private int IndexOfPendingImage()
    {
        for (var i = _capsules.Count - 1; i >= 0; i--)
        {
            if (_capsules[i].IsPendingImage)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Keeps the pending clipboard image last, so attached items stay together.</summary>
    private void AddCapsule(ContextCapsuleItem capsule)
    {
        var pendingIndex = IndexOfPendingImage();
        if (pendingIndex >= 0)
        {
            _capsules.Insert(pendingIndex, capsule);
        }
        else
        {
            _capsules.Add(capsule);
        }
    }

    private static ContextCapsuleItem CreatePastedTextCapsule(int number, string normalizedText)
    {
        var lineCount = PastedTextPolicy.CountLines(normalizedText);
        return new ContextCapsuleItem(
            Kind: CapsuleKind.PastedText,
            Key: $"::text::{number}",
            DisplayPath: Loc.Format("Str_Launcher_PastedTextCapsuleLabel", number, lineCount),
            ToolTipText: PastedTextPolicy.BuildPreview(normalizedText),
            FullPath: null,
            RawText: normalizedText,
            TextNumber: number,
            IsFileBackedText: PastedTextPolicy.RequiresFile(normalizedText));
    }

    private static ContextCapsuleItem CreatePathCapsule(string path, string workingDirectory, bool isUnboundWorkspace)
    {
        var isDir = Directory.Exists(path);
        var display = isUnboundWorkspace
            ? path
            : ContextSelectionNormalizer.ToContextDisplayPath(workingDirectory, path);
        return new ContextCapsuleItem(
            Kind: isDir ? CapsuleKind.Directory : CapsuleKind.File,
            Key: path,
            DisplayPath: isDir ? display + "\\" : display,
            ToolTipText: path,
            FullPath: path,
            RawText: null);
    }

    private void UpdateVisibility()
    {
        CapsulesScrollViewer.Visibility = _capsules.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static string NormalizeLocalPath(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : Path.TrimEndingDirectorySeparator(full);
    }

    private ContextCapsuleItem? FindCapsule(string? key) =>
        key is null
            ? null
            : _capsules.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));

    private bool RemoveCapsule(string? key)
    {
        var item = FindCapsule(key);
        if (item is null)
        {
            return false;
        }

        _capsules.Remove(item);
        if (item.IsPendingImage)
        {
            _pendingImage = null;
            if (!string.IsNullOrEmpty(item.ImageFingerprint))
            {
                PendingImageDismissed?.Invoke(item.ImageFingerprint);
            }
        }

        UpdateVisibility();
        CapsulesChanged?.Invoke();
        return true;
    }

    private void OnRemoveCapsuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string key })
        {
            if (string.Equals(key, _previewCapsuleKey, StringComparison.OrdinalIgnoreCase))
            {
                _pastedTextPopup?.Close();
            }

            RemoveCapsule(key);
        }

        FocusPromptRequested?.Invoke();
    }

    private void OnCapsuleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Claim the press so clickable capsules do not bubble to the window drag handler.
        if (sender is FrameworkElement { DataContext: ContextCapsuleItem { IsPastedText: true } or ContextCapsuleItem { IsPendingImage: true } })
        {
            e.Handled = true;
        }
    }

    private void OnCapsuleMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ContextCapsuleItem { IsPendingImage: true } })
        {
            e.Handled = true;
            PendingImageAcceptRequested?.Invoke();
            return;
        }

        if (_pastedTextPopup is null ||
            sender is not FrameworkElement { DataContext: ContextCapsuleItem { IsPastedText: true } capsule } anchor)
        {
            return;
        }

        e.Handled = true;
        void ShowPreview()
        {
            _previewCapsuleKey = capsule.Key;
            PastedTextPopup.PlacementTarget = anchor;
            PastedTextPreviewContent.Show(capsule, PastedTextPolicy.CountLines(capsule.RawText));
        }

        // Clicking the capsule whose preview just closed should leave it closed; another capsule opens right away.
        if (string.Equals(_previewCapsuleKey, capsule.Key, StringComparison.OrdinalIgnoreCase))
        {
            _pastedTextPopup.Toggle(beforeOpen: ShowPreview);
        }
        else
        {
            _pastedTextPopup.Close();
            ShowPreview();
            _pastedTextPopup.Open();
        }
    }

    /// <summary>Image files from Explorer decode their thumbnail only when the user hovers them.</summary>
    private void OnCapsuleToolTipOpening(object sender, System.Windows.Controls.ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement
            {
                DataContext: ContextCapsuleItem { IsImageFile: true, Thumbnail: null, FullPath: { } path },
                ToolTip: System.Windows.Controls.ToolTip { Content: System.Windows.Controls.Panel panel },
            })
        {
            return;
        }

        var image = panel.Children.OfType<System.Windows.Controls.Image>().FirstOrDefault();
        if (image is null || image.Source is not null || image.Tag is not null)
        {
            return;
        }

        // Tag marks the attempt so an unreadable file is not decoded again on every hover.
        image.Tag = path;
        if (ImageThumbnailLoader.TryLoadFile(path) is { } thumbnail)
        {
            image.Source = thumbnail;
        }
        else
        {
            image.Visibility = Visibility.Collapsed;
        }
    }

    private void OnPastedTextPopupClosed(object? sender, EventArgs e)
    {
        _pastedTextPopup?.NotifyClosed();
        PastedTextPreviewContent.Clear();
    }

    private void OnPastedTextExpandRequested()
    {
        var capsule = FindCapsule(_previewCapsuleKey);
        _pastedTextPopup?.Close();
        if (capsule?.RawText is { } text && RemoveCapsule(capsule.Key))
        {
            PastedTextExpandRequested?.Invoke(text);
        }
    }

    private void OnPastedTextRemoveRequested()
    {
        var key = _previewCapsuleKey;
        _pastedTextPopup?.Close();
        RemoveCapsule(key);
        FocusPromptRequested?.Invoke();
    }
}
