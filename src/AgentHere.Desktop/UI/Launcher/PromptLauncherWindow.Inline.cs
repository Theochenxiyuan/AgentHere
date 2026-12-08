using System.IO;
using System.Windows;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

/// <summary>
/// Inline one-shot runs: the compose area is swapped in place for <see cref="Launcher.Controls.InlineOutputView"/>
/// while a print / run / exec task streams its output into the launcher.
/// </summary>
public partial class PromptLauncherWindow
{
    private const double InlineOutputMinMaxHeight = 160;
    private const double InlineOutputMaxHeightWorkAreaRatio = 0.5;

    private InlineRunSession? _inlineSession;

    /// <summary>True while the inline output view replaces the compose area; deactivation hiding is suspended then.</summary>
    private bool IsInlineViewActive => _inlineSession is not null;

    private void InitializeInlineOutput()
    {
        InlineOutput.StopRequested += () => _inlineSession?.Control.Stop();
        InlineOutput.SwitchToTerminalRequested += RunInlineTaskInTerminal;
        InlineOutput.NewPromptRequested += StartNewPromptFromInline;
        InlineOutput.FollowUpWithOutputRequested += StartFollowUpFromInline;
        InlineOutput.RestoreInputRequested += RestoreInputFromInline;
    }

    /// <summary>Stops a running inline task (killing its process tree) and returns the launcher to the compose area.</summary>
    internal void CancelInlineRun() => EndInlineSession();

    private bool TryStartInlineRun(
        TargetProfile target,
        CliLaunchModeOption? launchMode,
        InvocationPayload payload,
        bool isUnboundWorkspace)
    {
        if (_onRunInline is null)
        {
            return false;
        }

        EndInlineSession();
        var agentModeLabel = FormatAgentModeLabel(target, launchMode);
        var modelLabel = FormatModelLabel(target, payload.ModelId);
        var session = new InlineRunSession(target, payload, isUnboundWorkspace, agentModeLabel, modelLabel, _templates, new InlineRunControl());
        _inlineSession = session;
        _retainedDraft = null;

        // A finished one-shot run never returns to editing the same task, so the compose area starts over.
        ResetComposeArea();
        CloseAllPopups();
        ComposePanel.Visibility = Visibility.Collapsed;
        InlineOutput.Visibility = Visibility.Visible;
        InlineOutput.Begin(payload, agentModeLabel, modelLabel);
        UpdatePromptMaxHeight();
        UpdateLayout();
        InlineOutput.FocusOutput();

        _ = RunInlineAsync(session);
        return true;
    }

    private async Task RunInlineAsync(InlineRunSession session)
    {
        var progress = new Progress<InlinePrintSnapshot>(snapshot =>
        {
            if (ReferenceEquals(_inlineSession, session))
            {
                InlineOutput.ApplySnapshot(snapshot);
            }
        });

        try
        {
            var result = await _onRunInline!(session.Target, session.Payload, session.IsUnboundWorkspace, progress, session.Control);
            if (!ReferenceEquals(_inlineSession, session))
            {
                return;
            }

            var stage = InlineOutputPolicy.ResolveFinalStage(result.ExitCode, result.Cancelled);
            var displayText = InlineOutputPolicy.ResolveDisplayText(stage, result.Stdout, result.Stderr);
            var showsStdout = !string.IsNullOrWhiteSpace(result.Stdout);
            var truncated = showsStdout ? result.StdoutTruncated : displayText.Length > 0 && result.StderrTruncated;
            var failureMessage = stage == InlineRunStage.Failed ? PromptLaunchService.DescribeFailure(result) : null;
            var renderAsMarkdown = showsStdout && stage != InlineRunStage.Failed;
            InlineOutput.Complete(stage, displayText, truncated, result.Elapsed, failureMessage, renderAsMarkdown);
        }
        catch (Exception exception)
        {
            if (ReferenceEquals(_inlineSession, session))
            {
                InlineOutput.Complete(
                    InlineRunStage.Failed,
                    string.Empty,
                    truncated: false,
                    elapsed: null,
                    Loc.Format("Str_Launcher_LaunchFailed", session.Target.DisplayName, exception.Message),
                    renderAsMarkdown: false);
            }
        }
        finally
        {
            session.Control.Dispose();
        }
    }

    private void EndInlineSession()
    {
        var session = _inlineSession;
        if (session is null)
        {
            return;
        }

        _inlineSession = null;
        session.Control.Stop();
        InlineOutput.Reset();
        InlineOutput.Visibility = Visibility.Collapsed;
        ComposePanel.Visibility = Visibility.Visible;
    }

    private void RunInlineTaskInTerminal()
    {
        var session = _inlineSession;
        if (session is null)
        {
            return;
        }

        session.Control.HandOffToTerminal();
        _lastSubmitCardBounds = WindowPlacementHelper.TryGetElementScreenBounds(LauncherCardBorder, out var cardBounds)
            ? cardBounds
            : null;
        HideLauncher();
        _ = ExecuteLaunchAsync(session.Target, session.Payload with { Mode = LaunchMode.SendTask }, session.IsUnboundWorkspace);
    }

    private void StartNewPromptFromInline()
    {
        EndInlineSession();
        ResetComposeArea();
        UpdateLayout();
        FocusPromptInput();
    }

    private void StartFollowUpFromInline(string outputText, bool isPartial)
    {
        var session = _inlineSession;
        if (session is null || string.IsNullOrWhiteSpace(outputText))
        {
            return;
        }

        EndInlineSession();
        ResetComposeArea();

        var capsuleText = InlineOutputPolicy.FormatFollowUpCapsuleText(
            session.AgentModeLabel,
            session.ModelLabel,
            session.Payload,
            session.Templates,
            outputText,
            isPartial,
            TryReadPastedTextFile);
        _ = CapsulesBar.TryAddPastedText(capsuleText);
        BottomBar.UpdateActionButtons();
        UpdateLayout();
        FocusPromptInput();
    }

    private static string? TryReadPastedTextFile(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void RestoreInputFromInline()
    {
        var session = _inlineSession;
        if (session is null)
        {
            return;
        }

        EndInlineSession();
        var payload = session.Payload;
        BottomBar.ApplySelection(session.Target.Id, payload.CliLaunchModeId, payload.ModelId);
        CapsulesBar.ResetFromPaths(_workingDirectory, payload.SelectedPaths ?? []);
        RestoreSelectedTextCapsule(payload.SelectedText);
        CapsulesBar.RestorePastedTexts(payload.PastedTexts);
        SetPromptText(payload.Prompt ?? string.Empty, isRecalled: false);
        PlaceholderText.Visibility = string.IsNullOrEmpty(PromptTextBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        BottomBar.UpdateActionButtons();
        UpdateLayout();
        FocusPromptInput();
    }

    private void ResetComposeArea()
    {
        ClearPendingClipboardImage();
        CapsulesBar.ResetFromPaths(_workingDirectory, []);
        SetPromptText(string.Empty, isRecalled: false);
        ResetHistoryBrowsing();
        PlaceholderText.Visibility = Visibility.Visible;
        TemplateSuggestions.Close();
        HideStatusBanner();
        BottomBar.UpdateActionButtons();
    }

    /// <summary>Enter / Ctrl+Shift+C while the inline output view is shown.</summary>
    private bool TryHandleInlineKey(System.Windows.Input.KeyEventArgs e)
    {
        if (!IsInlineViewActive || _popupCoordinator.HasOpenPopup)
        {
            return false;
        }

        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            return InlineOutput.TryTriggerPrimaryAction();
        }

        if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            _ = InlineOutput.CopyOutput();
            return true;
        }

        return false;
    }

    private void UpdateInlineOutputMaxHeight(double workAreaHeight)
    {
        var maxHeight = workAreaHeight * InlineOutputMaxHeightWorkAreaRatio / _uiScale;
        InlineOutput.SetOutputMaxHeight(Math.Max(InlineOutputMinMaxHeight, Math.Floor(maxHeight)));
    }

    private static string FormatAgentModeLabel(TargetProfile target, CliLaunchModeOption? launchMode)
    {
        if (launchMode is null)
        {
            return target.DisplayName;
        }

        var modeLabel = string.IsNullOrWhiteSpace(launchMode.Label) ? launchMode.Id : launchMode.Label;
        return target.DisplayName + " · " + modeLabel;
    }

    private static string? FormatModelLabel(TargetProfile target, string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return null;
        }

        var model = target.Models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
        return model is null ? ModelSelectionHelper.FormatShortDisplayName(modelId) : ModelSelectionHelper.FormatShortDisplayName(model);
    }

    private sealed record InlineRunSession(
        TargetProfile Target,
        InvocationPayload Payload,
        bool IsUnboundWorkspace,
        string AgentModeLabel,
        string? ModelLabel,
        IReadOnlyList<PromptTemplate> Templates,
        InlineRunControl Control);
}
