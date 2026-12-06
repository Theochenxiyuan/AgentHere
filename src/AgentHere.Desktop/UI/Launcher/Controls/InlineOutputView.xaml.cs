using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Launcher.Controls;

/// <summary>
/// Lower half of the launcher while a one-shot task runs inline: a read-only prompt quote, the cleaned output,
/// and a single bottom bar whose actions follow the run stage.
/// </summary>
public partial class InlineOutputView : System.Windows.Controls.UserControl
{
    private const int PromptToolTipMaxLength = 600;
    private static readonly TimeSpan CopiedFeedbackDuration = TimeSpan.FromSeconds(1.4);
    private static readonly TimeSpan MarkdownStreamThrottle = TimeSpan.FromMilliseconds(80);

    private enum CopyFeedbackTarget
    {
        None,
        Secondary,
        Primary,
    }

    private readonly DispatcherTimer _elapsedTimer;
    private readonly DispatcherTimer _copiedTimer;
    private readonly DispatcherTimer _markdownRenderTimer;
    private readonly Stopwatch _stopwatch = new();

    private InvocationPayload? _payload;
    private string _agentModeLabel = string.Empty;
    private string? _modelLabel;
    private InlineRunStage _stage = InlineRunStage.Waiting;
    private string _outputText = string.Empty;
    private bool _renderAsMarkdown = true;
    private bool _markdownDirty;
    private bool _outputTruncated;
    private string? _stderrLine;
    private bool _interactiveHint;
    private bool _firstOutputTimedOut;
    private string? _failureMessage;
    private bool _copyFailed;
    private TimeSpan? _finalElapsed;
    private CopyFeedbackTarget _copiedFeedback;

    public InlineOutputView()
    {
        InitializeComponent();
        Focusable = true;
        FocusVisualStyle = null;

        _elapsedTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _elapsedTimer.Tick += (_, _) => UpdateMeta();
        _copiedTimer = new DispatcherTimer { Interval = CopiedFeedbackDuration };
        _copiedTimer.Tick += (_, _) =>
        {
            _copiedTimer.Stop();
            _copiedFeedback = CopyFeedbackTarget.None;
            UpdateActions();
        };
        _markdownRenderTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = MarkdownStreamThrottle };
        _markdownRenderTimer.Tick += (_, _) =>
        {
            _markdownRenderTimer.Stop();
            if (_markdownDirty && _renderAsMarkdown)
            {
                _markdownDirty = false;
                RenderMarkdownDocument(scrollToHome: false);
            }
        };
    }

    internal event Action? StopRequested;

    internal event Action? SwitchToTerminalRequested;

    internal event Action? NewPromptRequested;

    internal event Action<string, bool>? FollowUpWithOutputRequested;

    internal event Action? RestoreInputRequested;

    internal InlineRunStage Stage => _stage;

    internal bool IsRunning => _stage is InlineRunStage.Waiting or InlineRunStage.Streaming;

    internal void Begin(InvocationPayload payload, string agentModeLabel, string? modelLabel)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ResetState();
        _payload = payload;
        _agentModeLabel = agentModeLabel;
        _modelLabel = string.IsNullOrWhiteSpace(modelLabel) ? null : modelLabel;
        _stage = InlineRunStage.Waiting;
        _stopwatch.Restart();
        _elapsedTimer.Start();
        StartPulse();
        UpdateVisuals();
    }

    internal void ApplySnapshot(InlinePrintSnapshot snapshot)
    {
        if (_payload is null || !IsRunning)
        {
            return;
        }

        _stderrLine = snapshot.LatestStderrLine;
        _interactiveHint = snapshot.InteractiveHintDetected;
        _firstOutputTimedOut = snapshot.FirstOutputTimedOut;
        _outputTruncated = snapshot.StdoutTruncated;
        if (snapshot.HasStdout)
        {
            if (_stage == InlineRunStage.Waiting)
            {
                _stage = InlineRunStage.Streaming;
                StopPulse();
            }

            SetOutputText(snapshot.Stdout, renderAsMarkdown: true, immediateMarkdown: false);
        }

        UpdateVisuals();
    }

    internal void Complete(
        InlineRunStage stage,
        string displayText,
        bool truncated,
        TimeSpan? elapsed,
        string? failureMessage,
        bool renderAsMarkdown = true)
    {
        if (_payload is null)
        {
            return;
        }

        _stage = stage;
        _stopwatch.Stop();
        _finalElapsed = elapsed ?? _stopwatch.Elapsed;
        _elapsedTimer.Stop();
        _markdownRenderTimer.Stop();
        StopPulse();
        _outputTruncated = truncated;
        _failureMessage = failureMessage;
        SetOutputText(displayText, renderAsMarkdown, immediateMarkdown: true);
        UpdateVisuals();
    }

    internal void Reset()
    {
        ResetState();
        _payload = null;
    }

    internal void SetOutputMaxHeight(double maxHeight)
    {
        OutputTextBox.MaxHeight = maxHeight;
        MarkdownOutputBox.MaxHeight = maxHeight;
    }

    internal void RefreshLocalizedText()
    {
        if (_renderAsMarkdown && _outputText.Length > 0)
        {
            RenderMarkdownDocument(scrollToHome: false);
        }

        UpdateVisuals();
    }

    internal void FocusOutput()
    {
        if (MarkdownOutputBox.IsVisible)
        {
            _ = Keyboard.Focus(MarkdownOutputBox);
        }
        else if (OutputTextBox.IsVisible)
        {
            _ = Keyboard.Focus(OutputTextBox);
        }
        else
        {
            _ = Keyboard.Focus(this);
        }
    }

    /// <summary>Runs the stage's primary action for Enter: copy a finished result or rerun a failed one in a terminal.</summary>
    internal bool TryTriggerPrimaryAction()
    {
        switch (_stage)
        {
            case InlineRunStage.Completed:
                _ = CopyOutput(CopyFeedbackTarget.Primary);
                return true;
            case InlineRunStage.Failed:
                SwitchToTerminalRequested?.Invoke();
                return true;
            default:
                return false;
        }
    }

    internal bool CopyOutput() => CopyOutput(_stage switch
    {
        InlineRunStage.Streaming => CopyFeedbackTarget.Secondary,
        InlineRunStage.Stopped or InlineRunStage.Completed => CopyFeedbackTarget.Primary,
        _ => CopyFeedbackTarget.None,
    });

    private bool CopyOutput(CopyFeedbackTarget feedback)
    {
        var text = _outputText.TrimEnd();
        if (text.Length == 0)
        {
            return false;
        }

        var copied = ClipboardTextWriter.TrySetText(text);
        _copyFailed = !copied;
        if (copied)
        {
            _copiedFeedback = feedback;
            _copiedTimer.Stop();
            _copiedTimer.Start();
        }

        UpdateVisuals();
        return copied;
    }

    private void ResetState()
    {
        _elapsedTimer.Stop();
        _copiedTimer.Stop();
        _markdownRenderTimer.Stop();
        _stopwatch.Reset();
        StopPulse();
        _stage = InlineRunStage.Waiting;
        _outputText = string.Empty;
        _renderAsMarkdown = true;
        _markdownDirty = false;
        OutputTextBox.Clear();
        MarkdownOutputBox.Document = new System.Windows.Documents.FlowDocument { PagePadding = new Thickness(0) };
        _outputTruncated = false;
        _stderrLine = null;
        _interactiveHint = false;
        _firstOutputTimedOut = false;
        _failureMessage = null;
        _copyFailed = false;
        _finalElapsed = null;
        _copiedFeedback = CopyFeedbackTarget.None;
    }

    private void SetOutputText(string text, bool renderAsMarkdown, bool immediateMarkdown)
    {
        var modeChanged = _renderAsMarkdown != renderAsMarkdown;
        var textChanged = !string.Equals(text, _outputText, StringComparison.Ordinal);
        if (!modeChanged && !textChanged && !(immediateMarkdown && _markdownDirty))
        {
            return;
        }

        var isFirstOutput = _outputText.Length == 0 && text.Length > 0;
        _renderAsMarkdown = renderAsMarkdown;

        if (renderAsMarkdown)
        {
            _outputText = text;
            if (text.Length == 0)
            {
                _markdownDirty = false;
                _markdownRenderTimer.Stop();
                MarkdownOutputBox.Document = new System.Windows.Documents.FlowDocument { PagePadding = new Thickness(0) };
                return;
            }

            if (isFirstOutput || immediateMarkdown || modeChanged)
            {
                _markdownDirty = false;
                _markdownRenderTimer.Stop();
                RenderMarkdownDocument(scrollToHome: isFirstOutput);
            }
            else
            {
                _markdownDirty = true;
                if (!_markdownRenderTimer.IsEnabled)
                {
                    _markdownRenderTimer.Start();
                }
            }

            return;
        }

        _markdownDirty = false;
        _markdownRenderTimer.Stop();

        var wasAtBottom = OutputTextBox.ExtentHeight - (OutputTextBox.VerticalOffset + OutputTextBox.ViewportHeight) < 4;
        if (!isFirstOutput && !modeChanged && text.StartsWith(_outputText, StringComparison.Ordinal))
        {
            OutputTextBox.AppendText(text[_outputText.Length..]);
        }
        else
        {
            OutputTextBox.Text = text;
        }

        _outputText = text;

        // Most CLIs buffer until the end, so a first output is usually the whole answer and reads from the top;
        // later chunks only follow the tail when the reader has not scrolled up.
        if (isFirstOutput || modeChanged)
        {
            OutputTextBox.ScrollToHome();
        }
        else if (wasAtBottom)
        {
            OutputTextBox.ScrollToEnd();
        }
    }

    private void RenderMarkdownDocument(bool scrollToHome)
    {
        var previousOffset = MarkdownOutputBox.VerticalOffset;
        var wasAtBottom = MarkdownOutputBox.ExtentHeight - (MarkdownOutputBox.VerticalOffset + MarkdownOutputBox.ViewportHeight) < 4;

        MarkdownOutputBox.Document = MarkdownFlowDocumentRenderer.Render(_outputText, MarkdownOutputBox);

        if (scrollToHome)
        {
            MarkdownOutputBox.ScrollToHome();
        }
        else if (wasAtBottom && previousOffset > 0)
        {
            MarkdownOutputBox.ScrollToEnd();
        }
        else if (previousOffset > 0)
        {
            MarkdownOutputBox.ScrollToVerticalOffset(previousOffset);
        }
    }

    private void UpdateVisuals()
    {
        if (_payload is null)
        {
            return;
        }

        var prompt = _payload.Prompt ?? string.Empty;
        PromptQuoteRun.Text = PromptHistoryOperations.GetFirstLine(prompt);
        PromptQuoteText.ToolTip = string.IsNullOrWhiteSpace(prompt)
            ? null
            : prompt.Length > PromptToolTipMaxLength ? prompt[..PromptToolTipMaxLength] + "…" : prompt;
        var badge = BuildContextBadge(_payload);
        ContextBadgeText.Text = badge ?? string.Empty;
        ContextBadge.Visibility = badge is null ? Visibility.Collapsed : Visibility.Visible;
        QuoteRow.Visibility = PromptQuoteRun.Text.Length == 0 && badge is null ? Visibility.Collapsed : Visibility.Visible;

        AgentModeText.Text = _agentModeLabel;
        UpdateMeta();
        UpdateCanvas();
        UpdateNotice();
        UpdateStatusDot();
        UpdateActions();
    }

    private void UpdateMeta()
    {
        var parts = new List<string>(3);
        if (_modelLabel is not null)
        {
            parts.Add(_modelLabel);
        }

        var stageText = _stage switch
        {
            InlineRunStage.Stopped => Loc.Get("Str_Inline_Stage_Stopped"),
            InlineRunStage.Completed => Loc.Get("Str_Inline_Stage_Completed"),
            InlineRunStage.Failed => Loc.Get("Str_Inline_Stage_Failed"),
            _ => null,
        };
        if (stageText is not null)
        {
            parts.Add(stageText);
        }

        parts.Add(InlineOutputPolicy.FormatElapsed(_finalElapsed ?? _stopwatch.Elapsed));
        MetaText.Text = string.Join(" · ", parts);
    }

    private void UpdateCanvas()
    {
        var waiting = _stage == InlineRunStage.Waiting;
        var hasText = _outputText.Length > 0;
        WaitingPanel.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        StderrSummaryText.Text = _stderrLine ?? string.Empty;
        StderrSummaryText.Visibility = waiting && !string.IsNullOrEmpty(_stderrLine) ? Visibility.Visible : Visibility.Collapsed;
        MarkdownOutputBox.Visibility = !waiting && hasText && _renderAsMarkdown ? Visibility.Visible : Visibility.Collapsed;
        OutputTextBox.Visibility = !waiting && hasText && !_renderAsMarkdown ? Visibility.Visible : Visibility.Collapsed;
        EmptyOutputText.Visibility = !waiting && !hasText ? Visibility.Visible : Visibility.Collapsed;
        OutputCanvas.Visibility = _stage == InlineRunStage.Failed && !hasText ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateNotice()
    {
        string? message = null;
        var isDanger = false;
        var waiting = _stage == InlineRunStage.Waiting;
        if (_stage == InlineRunStage.Failed && !string.IsNullOrWhiteSpace(_failureMessage))
        {
            message = _failureMessage;
            isDanger = true;
        }
        else if (_copyFailed)
        {
            message = Loc.Get("Str_Inline_Notice_CopyFailed");
            isDanger = true;
        }
        else if (waiting && _interactiveHint)
        {
            message = Loc.Get("Str_Inline_Notice_InteractiveHint");
        }
        else if (waiting && _firstOutputTimedOut)
        {
            message = Loc.Format("Str_Inline_Notice_Timeout", (int)InlineOutputPolicy.FirstOutputTimeout.TotalSeconds);
        }
        else if (_outputTruncated)
        {
            message = Loc.Get("Str_Inline_Notice_Truncated");
        }

        if (message is null)
        {
            NoticeText.Text = string.Empty;
            NoticeBanner.Visibility = Visibility.Collapsed;
            return;
        }

        NoticeBanner.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, isDanger ? "DangerBg" : "WarningBg");
        NoticeBanner.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, isDanger ? "DangerBorder" : "WarningBorder");
        NoticeText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, isDanger ? "DangerFg" : "WarningFg");
        NoticeText.Text = message;
        NoticeBanner.Visibility = Visibility.Visible;
    }

    private void UpdateStatusDot()
    {
        var key = _stage switch
        {
            InlineRunStage.Waiting => _interactiveHint || _firstOutputTimedOut ? "WarningFg" : "InfoFg",
            InlineRunStage.Streaming => "InfoFg",
            InlineRunStage.Stopped => "WarningFg",
            InlineRunStage.Completed => "SuccessFg",
            _ => "DangerFg",
        };
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
    }

    private void UpdateActions()
    {
        var hasText = _outputText.TrimEnd().Length > 0;
        var running = IsRunning;
        StopButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        PrimaryActionButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        FollowUpActionButton.Visibility = _stage is InlineRunStage.Completed or InlineRunStage.Stopped && hasText
            ? Visibility.Visible
            : Visibility.Collapsed;
        SecondaryActionButton.IsEnabled = true;
        PrimaryActionButton.IsEnabled = true;
        PrimaryEnterGlyph.Visibility = Visibility.Visible;

        switch (_stage)
        {
            case InlineRunStage.Waiting:
                SetSecondary("Str_Inline_Btn_SwitchToTerminal", "Str_Inline_ToolTip_SwitchToTerminal");
                break;
            case InlineRunStage.Streaming:
                SetSecondary(
                    _copiedFeedback == CopyFeedbackTarget.Secondary ? "Str_Inline_Btn_Copied" : "Str_Inline_Btn_Copy",
                    "Str_Inline_ToolTip_Copy");
                SecondaryActionButton.IsEnabled = hasText;
                break;
            case InlineRunStage.Stopped:
                SetSecondary("Str_Inline_Btn_NewPrompt", "Str_Inline_ToolTip_NewPrompt");
                SetPrimary(
                    _copiedFeedback == CopyFeedbackTarget.Primary ? "Str_Inline_Btn_Copied" : "Str_Inline_Btn_CopyPartial",
                    "Str_Inline_ToolTip_Copy");
                PrimaryEnterGlyph.Visibility = Visibility.Collapsed;
                PrimaryActionButton.IsEnabled = hasText;
                break;
            case InlineRunStage.Completed:
                SetSecondary("Str_Inline_Btn_NewPrompt", "Str_Inline_ToolTip_NewPrompt");
                SetPrimary(
                    _copiedFeedback == CopyFeedbackTarget.Primary ? "Str_Inline_Btn_Copied" : "Str_Inline_Btn_CopyResult",
                    "Str_Inline_ToolTip_CopyResult");
                PrimaryActionButton.IsEnabled = hasText;
                break;
            case InlineRunStage.Failed:
                SetSecondary("Str_Inline_Btn_RestoreInput", "Str_Inline_ToolTip_RestoreInput");
                SetPrimary("Str_Inline_Btn_RunInTerminal", "Str_Inline_ToolTip_RunInTerminal");
                break;
        }
    }

    private void SetSecondary(string textKey, string toolTipKey)
    {
        SecondaryActionText.Text = Loc.Get(textKey);
        SecondaryActionButton.ToolTip = Loc.Get(toolTipKey);
    }

    private void SetPrimary(string textKey, string toolTipKey)
    {
        PrimaryActionText.Text = Loc.Get(textKey);
        PrimaryActionButton.ToolTip = Loc.Get(toolTipKey);
    }

    private static string? BuildContextBadge(InvocationPayload payload)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrEmpty(payload.SelectedText))
        {
            var lineCount = payload.SelectedText.TrimEnd('\r', '\n').Split('\n').Length;
            parts.Add(Loc.Format("Str_Inline_Context_SelectedText", lineCount));
        }

        var paths = payload.SelectedPaths ?? [];
        if (paths.Count == 1)
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0]));
            parts.Add(string.IsNullOrEmpty(name) ? paths[0] : name);
        }
        else if (paths.Count > 1)
        {
            parts.Add(Loc.Format("Str_Inline_Context_Files", paths.Count));
        }

        var pastedCount = payload.PastedTexts?.Count ?? 0;
        if (pastedCount > 0)
        {
            parts.Add(Loc.Format("Str_Inline_Context_PastedTexts", pastedCount));
        }

        return parts.Count == 0 ? null : string.Join(" + ", parts);
    }

    private void StartPulse()
    {
        var animation = new DoubleAnimation(1, 0.25, new Duration(TimeSpan.FromMilliseconds(850)))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        PulseDot.BeginAnimation(OpacityProperty, animation);
    }

    private void StopPulse() => PulseDot.BeginAnimation(OpacityProperty, null);

    private void OnSecondaryActionClick(object sender, RoutedEventArgs e)
    {
        switch (_stage)
        {
            case InlineRunStage.Waiting:
                SwitchToTerminalRequested?.Invoke();
                break;
            case InlineRunStage.Streaming:
                _ = CopyOutput(CopyFeedbackTarget.Secondary);
                break;
            case InlineRunStage.Stopped:
            case InlineRunStage.Completed:
                NewPromptRequested?.Invoke();
                break;
            case InlineRunStage.Failed:
                RestoreInputRequested?.Invoke();
                break;
        }
    }

    private void OnPrimaryActionClick(object sender, RoutedEventArgs e)
    {
        switch (_stage)
        {
            case InlineRunStage.Stopped:
            case InlineRunStage.Completed:
                _ = CopyOutput(CopyFeedbackTarget.Primary);
                break;
            case InlineRunStage.Failed:
                SwitchToTerminalRequested?.Invoke();
                break;
        }
    }

    private void OnFollowUpActionClick(object sender, RoutedEventArgs e)
    {
        var text = _outputText.TrimEnd();
        if (text.Length == 0 || _stage is not (InlineRunStage.Completed or InlineRunStage.Stopped))
        {
            return;
        }

        FollowUpWithOutputRequested?.Invoke(text, _stage == InlineRunStage.Stopped);
    }

    private void OnStopClick(object sender, RoutedEventArgs e) => StopRequested?.Invoke();
}
