using System.Windows;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    /// <summary>
    /// Fills the launcher as if it had been opened from File Explorer, without showing, placing, or focusing it.
    /// </summary>
    internal void PrepareStaticPreview(
        string workingDirectory,
        IReadOnlyList<string> selectedPaths,
        string prompt,
        string targetId,
        string? launchModeId,
        string? modelId)
    {
        _currentEntryKind = LauncherEntryKind.ExplorerContextMenu;
        _hasCapturedDirectory = true;
        _hasManualDirectoryOverride = false;
        _retainedDraft = null;
        BottomBar.ApplySelection(targetId, launchModeId, modelId);
        PrepareContext(workingDirectory, selectedPaths, isUnbound: false);
        SetPromptText(prompt, isRecalled: false);
        BottomBar.UpdateActionButtons();
    }

    /// <summary>
    /// Removes the launcher card from this window so it can be placed in another visual tree.
    /// The window stops working as a launcher afterwards.
    /// </summary>
    internal FrameworkElement DetachPreviewContent()
    {
        var root = LauncherRootGrid;
        Content = null;
        root.Width = Width;
        return root;
    }
}
