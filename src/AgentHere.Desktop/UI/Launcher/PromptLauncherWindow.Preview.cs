using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;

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
    /// Shows a completed inline Markdown output inside the launcher for offscreen preview screenshots.
    /// </summary>
    internal void PrepareInlineOutputPreview(
        string workingDirectory,
        IReadOnlyList<string> selectedPaths,
        string prompt,
        string targetId,
        string? launchModeId,
        string? modelId,
        string markdownOutput,
        TimeSpan elapsed)
    {
        PrepareStaticPreview(workingDirectory, selectedPaths, prompt, targetId, launchModeId, modelId);

        var target = BottomBar.GetSelectedTarget();
        var activeLaunchMode = target is null ? null : BottomBar.GetEffectiveLaunchMode(target);
        var agentModeLabel = target is null ? targetId : FormatAgentModeLabel(target, activeLaunchMode);
        var modelLabel = target is null ? modelId : FormatModelLabel(target, modelId);
        var payload = new InvocationPayload(
            Cwd: workingDirectory,
            SelectedPaths: selectedPaths.ToArray(),
            Prompt: prompt,
            TargetId: targetId,
            Mode: LaunchMode.SendTask,
            ModelId: modelId,
            CliLaunchModeId: activeLaunchMode?.Id);

        CloseAllPopups();
        TemplateSuggestions.Close();
        ComposePanel.Visibility = Visibility.Collapsed;
        InlineOutput.Visibility = Visibility.Visible;
        InlineOutput.SetOutputMaxHeight(520);
        InlineOutput.Begin(payload, agentModeLabel, modelLabel);
        InlineOutput.Complete(
            InlineRunStage.Completed,
            markdownOutput,
            truncated: false,
            elapsed,
            failureMessage: null,
            renderAsMarkdown: true);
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

    internal FrameworkElement PreviewSendButton => BottomBar.SendTaskButton;

    internal void SetPreviewPrompt(string prompt)
    {
        SetPromptText(prompt, isRecalled: false);
        PlaceholderText.Visibility = string.IsNullOrEmpty(prompt) ? Visibility.Visible : Visibility.Collapsed;
        BottomBar.UpdateActionButtons();
    }

    internal Rect GetPreviewCaretRect()
    {
        var textLength = PromptTextBox.Text.Length;
        var rect = textLength == 0
            ? PromptTextBox.GetRectFromCharacterIndex(0, trailingEdge: false)
            : PromptTextBox.GetRectFromCharacterIndex(textLength, trailingEdge: true);
        if (rect.IsEmpty || double.IsNaN(rect.X) || double.IsNaN(rect.Y) || rect.Height <= 0)
        {
            return Rect.Empty;
        }

        var origin = PromptTextBox.TranslatePoint(new System.Windows.Point(rect.X, rect.Y), LauncherRootGrid);
        return new Rect(origin.X, origin.Y, rect.Width, rect.Height);
    }
}
