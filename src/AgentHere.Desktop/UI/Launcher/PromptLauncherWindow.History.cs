using System.IO;
using System.Windows;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private const int RecentPromptToolTipMaxLength = 600;

    private readonly PromptHistoryNavigator _historyNavigator = new();
    private bool _isSettingPromptText;
    private bool _promptTextIsRecalled;
    private string? _retainedDraft;

    /// <summary>True when the launcher holds prompt text the user typed and has not sent yet.</summary>
    internal bool HasUnsentPromptText => IsVisible
        ? HasUnsentManualText()
        : !string.IsNullOrWhiteSpace(_retainedDraft);

    private bool IsHistoryEnabled => _settings.IsPromptHistoryEnabled;

    private bool HasUnsentManualText() =>
        (!string.IsNullOrWhiteSpace(PromptTextBox.Text) || TemplateParameterBar.HasActiveTemplate) &&
        !_promptTextIsRecalled &&
        !_historyNavigator.IsBrowsing;

    private void SetPromptText(string text, bool isRecalled)
    {
        _isSettingPromptText = true;
        try
        {
            ApplyPromptWithTemplateParsing(text);
        }
        finally
        {
            _isSettingPromptText = false;
        }

        _promptTextIsRecalled = isRecalled && text.Length > 0;
        BottomBar.UpdateActionButtons();
    }

    private void OnPromptTextEditedForHistory()
    {
        if (_isSettingPromptText)
        {
            return;
        }

        _promptTextIsRecalled = false;
        _historyNavigator.Reset();
    }

    private void ResetHistoryBrowsing()
    {
        _historyNavigator.Reset();
        _promptTextIsRecalled = false;
    }

    private void RetainUnsentDraft() =>
        _retainedDraft = HasUnsentManualText() ? GetEffectiveRawPrompt() : null;

    private void RestoreRetainedDraft()
    {
        var draft = _retainedDraft;
        _retainedDraft = null;
        if (!string.IsNullOrEmpty(draft))
        {
            SetPromptText(draft, isRecalled: false);
        }
    }

    private bool TryHandleHistoryKey(System.Windows.Input.KeyEventArgs e)
    {
        if (!IsHistoryEnabled || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Up or Key.Down))
        {
            return false;
        }

        var isBrowsing = _historyNavigator.IsBrowsing;
        if (!isBrowsing && (PromptTextBox.Text.Length > 0 || TemplateParameterBar.HasActiveTemplate))
        {
            return false;
        }

        if (isBrowsing && !IsCaretOnBoundaryLine(first: e.Key == Key.Up))
        {
            return false;
        }

        string? next;
        if (e.Key == Key.Up)
        {
            _history.PruneExpired(_settings.PromptHistoryRetention);
            next = _historyNavigator.MoveOlder(GetEffectiveRawPrompt(), _history.Entries.Select(entry => entry.Prompt).ToArray());
            if (next is null)
            {
                return isBrowsing;
            }

            SetPromptText(next, isRecalled: true);
            return true;
        }

        next = _historyNavigator.MoveNewer();
        if (next is null)
        {
            return false;
        }

        SetPromptText(next, isRecalled: _historyNavigator.IsBrowsing);
        return true;
    }

    private bool IsCaretOnBoundaryLine(bool first)
    {
        var lineCount = PromptTextBox.LineCount;
        var lineIndex = PromptTextBox.GetLineIndexFromCharacterIndex(PromptTextBox.CaretIndex);
        if (lineCount <= 1 || lineIndex < 0)
        {
            return true;
        }

        return first ? lineIndex == 0 : lineIndex >= lineCount - 1;
    }

    private void OnHistoryChanged()
    {
        if (HeaderBar.IsRecentPromptsOpen)
        {
            RebuildRecentPrompts();
        }
    }

    private void RebuildRecentPrompts()
    {
        if (IsHistoryEnabled)
        {
            _history.PruneExpired(_settings.PromptHistoryRetention);
        }

        var items = IsHistoryEnabled
            ? _history.Entries
                .Take(PromptHistoryOperations.QuickListCount)
                .Select(CreateRecentPromptItem)
                .ToArray()
            : [];
        HeaderBar.RebuildRecentPrompts(items, IsHistoryEnabled);
    }

    private static RecentPromptItem CreateRecentPromptItem(PromptHistoryEntry entry)
    {
        var prompt = entry.Prompt.Length > RecentPromptToolTipMaxLength
            ? entry.Prompt[..RecentPromptToolTipMaxLength] + "…"
            : entry.Prompt;
        var directory = PromptHistoryDisplay.FormatDirectoryPath(entry);
        var toolTip = string.IsNullOrWhiteSpace(directory) ? prompt : prompt + "\n\n" + directory;
        return new RecentPromptItem(
            Id: entry.Id,
            FirstLine: entry.FirstLine,
            DirectoryName: PromptHistoryDisplay.FormatDirectoryName(entry),
            RelativeTime: PromptHistoryDisplay.FormatRelativeTime(entry.LaunchedAt),
            ToolTipText: toolTip,
            FailedVisibility: entry.LastLaunchFailed ? Visibility.Visible : Visibility.Collapsed);
    }

    private void OnRecentPromptSelected(string id)
    {
        var entry = _history.Find(id);
        if (entry is null)
        {
            RebuildRecentPrompts();
            return;
        }

        if (HasUnsentManualText() &&
            !string.Equals(GetEffectiveRawPrompt().Trim(), entry.Prompt, StringComparison.Ordinal))
        {
            HeaderBar.ShowRecentPromptReplaceConfirm(id);
            return;
        }

        ApplyRecentPrompt(entry);
    }

    private void OnRecentPromptReplaceConfirmed(string id)
    {
        var entry = _history.Find(id);
        if (entry is null)
        {
            RebuildRecentPrompts();
            return;
        }

        ApplyRecentPrompt(entry);
    }

    private void ApplyRecentPrompt(PromptHistoryEntry entry)
    {
        EndInlineSession();
        HeaderBar.CloseRecentPrompts();
        _historyNavigator.Reset();
        SetPromptText(entry.Prompt, isRecalled: true);
        FocusPromptInput();
    }

    private void OnOpenHistoryRequested()
    {
        RetainUnsentDraft();
        HideLauncher();
        _onOpenHistory();
    }

    /// <summary>
    /// Shows the launcher with the full context of a history entry so it can be edited and sent again.
    /// Files that no longer exist are dropped, and anything that could not be restored is reported in the banner.
    /// </summary>
    internal void ShowWithHistoryEntry(PromptHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var warnings = new List<string>();
        _currentEntryKind = LauncherEntryKind.QuickLaunch;
        _activeSessionId++;
        _hasManualDirectoryOverride = false;
        _retainedDraft = null;

        if (!BottomBar.ApplySelection(entry.TargetId, entry.CliLaunchModeId, entry.ModelId))
        {
            SelectInitialTargetForEntry(LauncherEntryKind.QuickLaunch);
            warnings.Add(Loc.Format(
                "Str_Launcher_History_TargetUnavailable",
                string.IsNullOrWhiteSpace(entry.TargetDisplayName) ? entry.TargetId : entry.TargetDisplayName));
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string cwd;
        bool isUnbound;
        if (entry.IsUnboundWorkspace)
        {
            cwd = Directory.Exists(entry.WorkingDirectory) ? entry.WorkingDirectory : userProfile;
            isUnbound = true;
        }
        else if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory) && Directory.Exists(entry.WorkingDirectory))
        {
            cwd = WorkingDirectoryResolver.NormalizeDirectoryPath(entry.WorkingDirectory);
            isUnbound = false;
        }
        else
        {
            cwd = Directory.Exists(_workingDirectory) ? _workingDirectory : ScratchWorkspace.EnsureCreated();
            isUnbound = _isUnboundWorkspace;
            warnings.Add(Loc.Format("Str_Launcher_History_DirectoryMissing", entry.WorkingDirectory));
        }

        _hasCapturedDirectory = !isUnbound;
        var existingPaths = entry.SelectedPaths.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
        if (existingPaths.Length < entry.SelectedPaths.Count)
        {
            warnings.Add(Loc.Format("Str_Launcher_History_FilesMissing", entry.SelectedPaths.Count - existingPaths.Length));
        }

        PrepareContext(cwd, existingPaths, isUnbound);
        RestoreSelectedTextCapsule(entry.SelectedText);
        CapsulesBar.RestorePastedTexts(entry.PastedTexts);
        SetPromptText(entry.Prompt, isRecalled: false);
        BottomBar.UpdateActionButtons();

        if (warnings.Count > 0)
        {
            ShowStatusBanner(string.Join(" ", warnings), isWarning: true);
        }

        ShowAndFocus(cursorPosition: null, explorerWindowHandle: 0);
    }

    private void RestoreAfterFailedLaunch(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace, string message)
    {
        if (IsVisible && HasPromptContent())
        {
            // The user already moved on to a new prompt; keep it and only report the failure.
            ShowStatusBanner(message);
            return;
        }

        _activeSessionId++;
        _hasCapturedDirectory = !isUnboundWorkspace;
        _hasManualDirectoryOverride = false;
        _retainedDraft = null;
        BottomBar.ApplySelection(target.Id, payload.CliLaunchModeId, payload.ModelId);

        var cwd = string.IsNullOrWhiteSpace(payload.Cwd)
            ? isUnboundWorkspace
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : ScratchWorkspace.EnsureCreated()
            : payload.Cwd;
        PrepareContext(cwd, payload.SelectedPaths ?? [], isUnboundWorkspace);
        RestoreSelectedTextCapsule(payload.SelectedText);
        CapsulesBar.RestorePastedTexts(payload.PastedTexts);
        SetPromptText(payload.Prompt ?? string.Empty, isRecalled: false);
        BottomBar.UpdateActionButtons();
        ShowStatusBanner(message);
        ShowAndFocus(cursorPosition: null, explorerWindowHandle: 0);
    }

    private void RestoreSelectedTextCapsule(string? selectedText)
    {
        var captured = SelectionCapturePolicy.NormalizeAndClamp(selectedText);
        if (captured is not null)
        {
            InsertOrReplaceSelectedTextCapsule(captured, showTruncationBanner: false);
        }
    }
}
