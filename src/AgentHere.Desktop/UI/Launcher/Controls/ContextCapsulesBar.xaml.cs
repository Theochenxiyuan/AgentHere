using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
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

    private readonly ObservableCollection<ContextCapsuleItem> _capsules = [];

    // Image numbers are never reused within a launcher session, so "图片 2" keeps meaning the same image after removals.
    private int _nextImageNumber = 1;

    public ContextCapsulesBar()
    {
        InitializeComponent();
        SelectedCapsulesItems.ItemsSource = _capsules;
    }

    internal event Action? CapsulesChanged;
    internal event Action? FocusPromptRequested;

    internal bool HasCapsules => _capsules.Count > 0;

    internal string[] GetSelectedFilePaths() =>
        _capsules
            .Where(c => !c.IsSelectedText && !string.IsNullOrWhiteSpace(c.FullPath))
            .Select(c => c.FullPath!)
            .ToArray();

    /// <summary>
    /// Returns every attached path in capsule order, saving pasted images through <paramref name="saveImage"/> first.
    /// Each saved image turns into a regular file capsule, so a failure midway never saves the same image twice.
    /// </summary>
    internal string[] ResolveSelectedPaths(
        string workingDirectory,
        bool isUnboundWorkspace,
        Func<byte[], int, string> saveImage)
    {
        for (var i = 0; i < _capsules.Count; i++)
        {
            var capsule = _capsules[i];
            if (!capsule.IsImage || capsule.ImagePng is null)
            {
                continue;
            }

            var savedPath = saveImage(capsule.ImagePng, capsule.ImageNumber);
            _capsules[i] = CreatePathCapsule(savedPath, workingDirectory, isUnboundWorkspace);
        }

        return GetSelectedFilePaths();
    }

    internal bool TryAddPastedImage(ClipboardImage image)
    {
        if (_capsules.Count(c => !c.IsSelectedText) >= ExplorerActivationProtocol.MaximumSelectedPathCount)
        {
            return false;
        }

        var number = _nextImageNumber++;
        _capsules.Add(new ContextCapsuleItem(
            Kind: CapsuleKind.Image,
            Key: $"::image::{number}",
            DisplayPath: Loc.Format("Str_Launcher_PastedImageCapsuleLabel", number),
            ToolTipText: $"{image.PixelWidth}×{image.PixelHeight}",
            FullPath: null,
            RawText: null,
            ImagePng: image.PngBytes,
            Thumbnail: image.Thumbnail,
            ImageNumber: number));
        UpdateVisibility();
        return true;
    }

    internal string? GetSelectedText() =>
        _capsules.FirstOrDefault(c => c.IsSelectedText)?.RawText;

    internal void ResetFromPaths(string cwd, IReadOnlyList<string> selectedPaths)
    {
        _capsules.Clear();

        // Restored pasted images (failed launch, history refill) keep their numbers; new pastes continue after them.
        _nextImageNumber = 1 + selectedPaths
            .Select(path => PastedImageStore.TryParseSequence(path, out var sequence) ? sequence : 0)
            .DefaultIfEmpty(0)
            .Max();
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

        var currentFileCount = _capsules.Count(c => !c.IsSelectedText);
        var availableSlots = Math.Max(0, ExplorerActivationProtocol.MaximumSelectedPathCount - currentFileCount);
        var toAdd = candidates.Take(availableSlots).ToList();

        foreach (var path in toAdd)
        {
            _capsules.Add(CreatePathCapsule(path, workingDirectory, isUnboundWorkspace: false));
        }

        UpdateVisibility();

        int? truncatedTotal = candidates.Count > availableSlots
            ? currentFileCount + candidates.Count
            : null;
        return new AppendDroppedPathsResult(HasCandidates: true, TruncatedAttemptedTotal: truncatedTotal);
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

    private void OnRemoveCapsuleClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string key })
        {
            var item = _capsules.FirstOrDefault(c =>
                string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
            if (item is not null)
            {
                _capsules.Remove(item);
                UpdateVisibility();
                CapsulesChanged?.Invoke();
            }
        }

        FocusPromptRequested?.Invoke();
    }
}
