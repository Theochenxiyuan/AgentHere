using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class TemplateBodyEditor : System.Windows.Controls.UserControl
{
    private const int MaxUndoEntries = 120;
    private const double UndoCoalesceMilliseconds = 650d;

    private static readonly System.Windows.Media.FontFamily UiFontFamily = new("Segoe UI, Microsoft YaHei UI");
    private static readonly System.Windows.Media.FontFamily MonoFontFamily = new("Cascadia Mono, Consolas, Microsoft YaHei UI");

    private readonly List<UndoSnapshot> _undoStack = [];
    private readonly List<UndoSnapshot> _redoStack = [];
    private readonly System.Windows.Controls.ToolTip _tokenToolTip;
    private readonly DispatcherTimer _hoverTimer;

    private string _currentText = string.Empty;
    private TemplateBodyAnalysis _latestAnalysis = TemplateParameterParser.Analyze(string.Empty);
    private TemplateBodySpan? _hoveredSpan;
    private TemplateBodySpan? _pendingHoverSpan;
    private bool _suppressDocumentEvents;
    private bool _isImeComposing;
    private bool _needsDeferredSync;
    private DateTime _lastUndoPushUtc = DateTime.MinValue;

    public TemplateBodyEditor()
    {
        _suppressDocumentEvents = true;
        InitializeComponent();

        _tokenToolTip = new System.Windows.Controls.ToolTip
        {
            Placement = PlacementMode.Relative,
            PlacementTarget = EditorBox,
            MaxWidth = 420,
            IsHitTestVisible = false,
        };

        _hoverTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(160),
        };
        _hoverTimer.Tick += OnHoverTimerTick;

        RegisterCommandBindings();
        System.Windows.DataObject.AddPastingHandler(EditorBox, OnEditorPasting);
        TextCompositionManager.AddPreviewTextInputStartHandler(EditorBox, OnPreviewTextInputStart);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(EditorBox, OnPreviewTextInputUpdate);
        TextCompositionManager.AddPreviewTextInputHandler(EditorBox, OnPreviewTextInputCommitted);

        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                HideTokenToolTip();
            }
        };
        Unloaded += (_, _) => HideTokenToolTip();

        _suppressDocumentEvents = false;
        SetText(string.Empty);
    }

    internal event Action? TextChanged;

    internal string Text
    {
        get => _currentText;
        set => SetText(value);
    }

    internal TemplateBodyAnalysis LatestAnalysis => _latestAnalysis;

    internal void SetText(string? value)
    {
        var normalized = NormalizeNewLines(value ?? string.Empty);
        _isImeComposing = false;
        _needsDeferredSync = false;
        HideTokenToolTip();

        _currentText = normalized;
        _latestAnalysis = TemplateParameterParser.Analyze(normalized);
        _undoStack.Clear();
        _redoStack.Clear();
        _undoStack.Add(new UndoSnapshot(normalized, normalized.Length));
        _lastUndoPushUtc = DateTime.MinValue;

        ApplyDocumentText(normalized, _latestAnalysis.Spans, preserveSelection: false, selectionStart: 0, selectionLength: 0);
    }

    internal void FocusEditor()
    {
        _ = Keyboard.Focus(EditorBox);
        EditorBox.Focus();
    }

    internal void InsertText(string snippet, int selectRelativeStart = -1, int selectLength = 0)
    {
        if (string.IsNullOrEmpty(snippet))
        {
            return;
        }

        var normalizedSnippet = NormalizeNewLines(snippet);
        var (selStart, selEnd) = GetSelectionOffsets();
        ReplaceRange(selStart, selEnd, normalizedSnippet, selectRelativeStart, selectLength, focusEditor: true);
    }

    internal void RefreshLocalizedText()
    {
        if (_hoveredSpan is not null && _tokenToolTip.IsOpen)
        {
            _tokenToolTip.Content = BuildSpanToolTipContent(_hoveredSpan);
        }
    }

    private void RegisterCommandBindings()
    {
        EditorBox.CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, OnUndoExecuted, OnUndoCanExecute));
        EditorBox.CommandBindings.Add(new CommandBinding(ApplicationCommands.Redo, OnRedoExecuted, OnRedoCanExecute));
        EditorBox.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, OnCopyExecuted, OnHasSelectionCanExecute));
        EditorBox.CommandBindings.Add(new CommandBinding(ApplicationCommands.Cut, OnCutExecuted, OnHasSelectionCanExecute));
        EditorBox.CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, OnPasteExecuted, OnPasteCanExecute));

        RoutedUICommand[] blockedCommands =
        [
            EditingCommands.ToggleBold,
            EditingCommands.ToggleItalic,
            EditingCommands.ToggleUnderline,
            EditingCommands.ToggleSubscript,
            EditingCommands.ToggleSuperscript,
            EditingCommands.IncreaseFontSize,
            EditingCommands.DecreaseFontSize,
            EditingCommands.AlignLeft,
            EditingCommands.AlignCenter,
            EditingCommands.AlignRight,
            EditingCommands.AlignJustify,
            EditingCommands.ToggleBullets,
            EditingCommands.ToggleNumbering,
            EditingCommands.IncreaseIndentation,
            EditingCommands.DecreaseIndentation,
        ];

        foreach (var command in blockedCommands)
        {
            EditorBox.CommandBindings.Add(new CommandBinding(
                command,
                static (_, e) => e.Handled = true,
                static (_, e) =>
                {
                    e.CanExecute = false;
                    e.Handled = true;
                }));
        }
    }

    private void OnUndoCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = _undoStack.Count > 1;
        e.Handled = true;
    }

    private void OnUndoExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        ExecuteUndo();
    }

    private void OnRedoCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = _redoStack.Count > 0;
        e.Handled = true;
    }

    private void OnRedoExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        ExecuteRedo();
    }

    private void ExecuteUndo()
    {
        if (_undoStack.Count <= 1)
        {
            return;
        }

        HideTokenToolTip();
        var current = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _redoStack.Add(current);

        var previous = _undoStack[^1];
        RestoreSnapshot(previous);
    }

    private void ExecuteRedo()
    {
        if (_redoStack.Count == 0)
        {
            return;
        }

        HideTokenToolTip();
        var next = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _undoStack.Add(next);

        RestoreSnapshot(next);
    }

    private void OnHasSelectionCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = !EditorBox.Selection.IsEmpty;
        e.Handled = true;
    }

    private void OnCopyExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        CopySelectionToClipboard();
    }

    private void OnCutExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!CopySelectionToClipboard())
        {
            return;
        }

        var (selStart, selEnd) = GetSelectionOffsets();
        ReplaceRange(selStart, selEnd, string.Empty, selectRelativeStart: -1, selectLength: 0, focusEditor: false);
    }

    private void OnPasteCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = TryGetClipboardPlainText(out _);
        e.Handled = true;
    }

    private void OnPasteExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!TryGetClipboardPlainText(out var pasted))
        {
            return;
        }

        var (selStart, selEnd) = GetSelectionOffsets();
        ReplaceRange(selStart, selEnd, pasted, selectRelativeStart: -1, selectLength: 0, focusEditor: false);
    }

    private void OnEditorPasting(object sender, DataObjectPastingEventArgs e)
    {
        e.CancelCommand();
        var raw = e.DataObject.GetDataPresent(System.Windows.DataFormats.UnicodeText)
            ? e.DataObject.GetData(System.Windows.DataFormats.UnicodeText) as string
            : e.DataObject.GetDataPresent(System.Windows.DataFormats.Text)
                ? e.DataObject.GetData(System.Windows.DataFormats.Text) as string
                : null;
        if (string.IsNullOrEmpty(raw))
        {
            return;
        }

        var normalized = NormalizeNewLines(raw);
        var (selStart, selEnd) = GetSelectionOffsets();
        ReplaceRange(selStart, selEnd, normalized, selectRelativeStart: -1, selectLength: 0, focusEditor: false);
    }

    private void OnEditorPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        HideTokenToolTip();

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)
        {
            if (_redoStack.Count > 0)
            {
                ExecuteRedo();
                e.Handled = true;
            }
        }
    }

    private void OnPreviewTextInputStart(object sender, TextCompositionEventArgs e)
    {
        _isImeComposing = true;
        HideTokenToolTip();
    }

    private void OnPreviewTextInputUpdate(object sender, TextCompositionEventArgs e)
    {
        _isImeComposing = !string.IsNullOrEmpty(e.TextComposition?.CompositionText);
        if (!_isImeComposing && _needsDeferredSync)
        {
            ScheduleDeferredSync();
        }
    }

    private void OnPreviewTextInputCommitted(object sender, TextCompositionEventArgs e)
    {
        var wasComposing = _isImeComposing;
        _isImeComposing = false;
        if (wasComposing)
        {
            ScheduleDeferredSync();
        }
    }

    private void OnEditorLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        HideTokenToolTip();
        if (_isImeComposing || _needsDeferredSync)
        {
            _isImeComposing = false;
            SyncFromDocument();
        }
    }

    private void OnEditorScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange != 0 || e.HorizontalChange != 0)
        {
            HideTokenToolTip();
        }
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressDocumentEvents)
        {
            return;
        }

        if (_isImeComposing)
        {
            _needsDeferredSync = true;
            return;
        }

        SyncFromDocument();
    }

    private void ScheduleDeferredSync()
    {
        _ = Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (!_isImeComposing && _needsDeferredSync)
                {
                    SyncFromDocument();
                }
            }),
            DispatcherPriority.Input);
    }

    private void SyncFromDocument()
    {
        _needsDeferredSync = false;
        HideTokenToolTip();

        var extracted = NormalizeNewLines(ExtractPlainText(EditorBox.Document));
        var (selStart, selEnd) = GetSelectionOffsets();

        var previousText = _currentText;
        _currentText = extracted;
        _latestAnalysis = TemplateParameterParser.Analyze(extracted);

        if (!string.Equals(previousText, extracted, StringComparison.Ordinal))
        {
            RecordUndoSnapshot(previousText, extracted, selEnd, allowCoalesce: true);
        }

        ApplyDocumentText(extracted, _latestAnalysis.Spans, preserveSelection: true, selStart, selEnd - selStart);

        if (!string.Equals(previousText, extracted, StringComparison.Ordinal))
        {
            TextChanged?.Invoke();
        }
    }

    private void ReplaceRange(
        int start,
        int end,
        string replacement,
        int selectRelativeStart,
        int selectLength,
        bool focusEditor)
    {
        HideTokenToolTip();
        _isImeComposing = false;
        _needsDeferredSync = false;

        start = Math.Clamp(start, 0, _currentText.Length);
        end = Math.Clamp(end, start, _currentText.Length);

        var updated = string.Concat(_currentText.AsSpan(0, start), replacement, _currentText.AsSpan(end));
        var newSelStart = selectRelativeStart >= 0
            ? Math.Clamp(start + selectRelativeStart, 0, updated.Length)
            : start + replacement.Length;
        var newSelLength = selectRelativeStart >= 0
            ? Math.Clamp(selectLength, 0, updated.Length - newSelStart)
            : 0;

        var previousText = _currentText;
        _currentText = updated;
        _latestAnalysis = TemplateParameterParser.Analyze(updated);

        if (!string.Equals(previousText, updated, StringComparison.Ordinal))
        {
            RecordUndoSnapshot(previousText, updated, newSelStart + newSelLength, allowCoalesce: false);
        }

        ApplyDocumentText(updated, _latestAnalysis.Spans, preserveSelection: true, newSelStart, newSelLength);

        if (focusEditor)
        {
            FocusEditor();
        }

        if (!string.Equals(previousText, updated, StringComparison.Ordinal))
        {
            TextChanged?.Invoke();
        }
    }

    private void RestoreSnapshot(UndoSnapshot snapshot)
    {
        _isImeComposing = false;
        _needsDeferredSync = false;

        var changed = !string.Equals(_currentText, snapshot.Text, StringComparison.Ordinal);
        _currentText = snapshot.Text;
        _latestAnalysis = TemplateParameterParser.Analyze(snapshot.Text);
        ApplyDocumentText(snapshot.Text, _latestAnalysis.Spans, preserveSelection: true, snapshot.CaretOffset, selectionLength: 0);

        if (changed)
        {
            TextChanged?.Invoke();
        }
    }

    private void RecordUndoSnapshot(string previousText, string nextText, int caretOffset, bool allowCoalesce)
    {
        _redoStack.Clear();

        var now = DateTime.UtcNow;
        var lengthDelta = Math.Abs(nextText.Length - previousText.Length);
        var canCoalesce = allowCoalesce &&
                          _undoStack.Count > 1 &&
                          lengthDelta == 1 &&
                          (now - _lastUndoPushUtc).TotalMilliseconds <= UndoCoalesceMilliseconds &&
                          !ContainsBoundaryEdit(previousText, nextText);

        var entry = new UndoSnapshot(nextText, Math.Clamp(caretOffset, 0, nextText.Length));
        if (canCoalesce)
        {
            _undoStack[^1] = entry;
        }
        else
        {
            _undoStack.Add(entry);
            if (_undoStack.Count > MaxUndoEntries)
            {
                _undoStack.RemoveAt(0);
            }
        }

        _lastUndoPushUtc = now;
    }

    private static bool ContainsBoundaryEdit(string before, string after)
    {
        var minLen = Math.Min(before.Length, after.Length);
        var diffIdx = 0;
        while (diffIdx < minLen && before[diffIdx] == after[diffIdx])
        {
            diffIdx++;
        }

        var changedChar = after.Length > before.Length
            ? after[diffIdx]
            : before[diffIdx];

        return char.IsWhiteSpace(changedChar) || changedChar is '{' or '}';
    }

    private void ApplyDocumentText(
        string text,
        IReadOnlyList<TemplateBodySpan> spans,
        bool preserveSelection,
        int selectionStart,
        int selectionLength)
    {
        var lines = text.Split('\n');
        var document = EditorBox.Document;
        var existingParagraphs = document.Blocks.OfType<Paragraph>().ToList();
        var hasNonParagraphBlocks = document.Blocks.Count != existingParagraphs.Count;
        var anyModified = hasNonParagraphBlocks || existingParagraphs.Count != lines.Length;

        var lineSegments = BuildLineSegments(lines, spans);
        if (!anyModified)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (!ParagraphMatchesSegments(existingParagraphs[i], lineSegments[i]))
                {
                    anyModified = true;
                    break;
                }
            }
        }

        if (!anyModified)
        {
            if (preserveSelection)
            {
                // Keep caller-requested selection intact for programmatic inserts even if runs matched.
                var (curStart, curEnd) = GetSelectionOffsets();
                if (curStart != selectionStart || (curEnd - curStart) != selectionLength)
                {
                    RestoreSelection(selectionStart, selectionLength);
                }
            }

            return;
        }

        _suppressDocumentEvents = true;
        try
        {
            if (hasNonParagraphBlocks)
            {
                document.Blocks.Clear();
                existingParagraphs.Clear();
            }

            while (existingParagraphs.Count > lines.Length)
            {
                var last = existingParagraphs[^1];
                document.Blocks.Remove(last);
                existingParagraphs.RemoveAt(existingParagraphs.Count - 1);
            }

            for (var i = 0; i < lines.Length; i++)
            {
                Paragraph paragraph;
                if (i < existingParagraphs.Count)
                {
                    paragraph = existingParagraphs[i];
                    if (ParagraphMatchesSegments(paragraph, lineSegments[i]))
                    {
                        continue;
                    }

                    paragraph.Inlines.Clear();
                }
                else
                {
                    paragraph = new Paragraph
                    {
                        Margin = new Thickness(0),
                    };
                    document.Blocks.Add(paragraph);
                    existingParagraphs.Add(paragraph);
                }

                foreach (var segment in lineSegments[i])
                {
                    paragraph.Inlines.Add(CreateStyledRun(segment));
                }
            }

            if (preserveSelection)
            {
                RestoreSelection(selectionStart, selectionLength);
            }
            else
            {
                var startPtr = GetPointerAtCharOffset(document, 0);
                EditorBox.Selection.Select(startPtr, startPtr);
            }
        }
        finally
        {
            _suppressDocumentEvents = false;
        }
    }

    private void RestoreSelection(int selectionStart, int selectionLength)
    {
        var document = EditorBox.Document;
        var clampedStart = Math.Clamp(selectionStart, 0, _currentText.Length);
        var clampedEnd = Math.Clamp(clampedStart + Math.Max(0, selectionLength), clampedStart, _currentText.Length);

        var startPtr = GetPointerAtCharOffset(document, clampedStart);
        var endPtr = clampedEnd == clampedStart
            ? startPtr
            : GetPointerAtCharOffset(document, clampedEnd);
        EditorBox.Selection.Select(startPtr, endPtr);
    }

    private static List<StyledSegment>[] BuildLineSegments(string[] lines, IReadOnlyList<TemplateBodySpan> spans)
    {
        var result = new List<StyledSegment>[lines.Length];
        var spanIndex = 0;
        var lineStart = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var lineEnd = lineStart + line.Length;
            var segments = new List<StyledSegment>();
            var cursor = lineStart;

            while (spanIndex < spans.Count && spans[spanIndex].StartIndex + spans[spanIndex].Length <= lineStart)
            {
                spanIndex++;
            }

            while (spanIndex < spans.Count && spans[spanIndex].StartIndex < lineEnd)
            {
                var span = spans[spanIndex];
                var spanStart = Math.Max(span.StartIndex, lineStart);
                var spanEnd = Math.Min(span.StartIndex + span.Length, lineEnd);

                if (spanStart > cursor)
                {
                    segments.Add(new StyledSegment(line.Substring(cursor - lineStart, spanStart - cursor), RunVisualStyle.Plain));
                }

                if (spanEnd > spanStart)
                {
                    segments.Add(new StyledSegment(
                        line.Substring(spanStart - lineStart, spanEnd - spanStart),
                        ResolveRunStyle(span)));
                }

                cursor = spanEnd;
                spanIndex++;
            }

            if (cursor < lineEnd)
            {
                segments.Add(new StyledSegment(line[(cursor - lineStart)..], RunVisualStyle.Plain));
            }

            result[i] = segments;
            lineStart = lineEnd + 1; // +1 for '\n'
        }

        return result;
    }

    private static RunVisualStyle ResolveRunStyle(TemplateBodySpan span) =>
        span.Kind switch
        {
            TemplateBodySpanKind.Cwd or TemplateBodySpanKind.Files or TemplateBodySpanKind.Input => RunVisualStyle.BuiltIn,
            TemplateBodySpanKind.Error => RunVisualStyle.Error,
            TemplateBodySpanKind.Parameter => span.Parameter?.IsRequired == true
                ? RunVisualStyle.ParamRequired
                : RunVisualStyle.ParamOptional,
            _ => RunVisualStyle.Plain,
        };

    private static bool ParagraphMatchesSegments(Paragraph paragraph, List<StyledSegment> expected)
    {
        if (paragraph.Margin != new Thickness(0))
        {
            return false;
        }

        if (paragraph.Inlines.Count != expected.Count)
        {
            return false;
        }

        var index = 0;
        foreach (var inline in paragraph.Inlines)
        {
            if (inline is not Run run)
            {
                return false;
            }

            var target = expected[index++];
            if (run.Tag is not RunVisualStyle style ||
                style != target.Style ||
                !string.Equals(run.Text, target.Text, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static Run CreateStyledRun(StyledSegment segment)
    {
        var run = new Run(segment.Text)
        {
            Tag = segment.Style,
        };

        switch (segment.Style)
        {
            case RunVisualStyle.BuiltIn:
                run.SetResourceReference(TextElement.ForegroundProperty, "InfoFg");
                run.SetResourceReference(TextElement.BackgroundProperty, "DesktopBadgeBg");
                break;

            case RunVisualStyle.ParamRequired:
                run.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
                run.SetResourceReference(TextElement.BackgroundProperty, "BgCodeBadge");
                run.FontWeight = FontWeights.SemiBold;
                break;

            case RunVisualStyle.ParamOptional:
                run.SetResourceReference(TextElement.ForegroundProperty, "TextCode");
                run.SetResourceReference(TextElement.BackgroundProperty, "BgCodeBadge");
                break;

            case RunVisualStyle.Error:
                run.SetResourceReference(TextElement.ForegroundProperty, "DangerFg");
                run.SetResourceReference(TextElement.BackgroundProperty, "DangerBg");
                run.TextDecorations = TextDecorations.Underline;
                break;

            default:
                run.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
                break;
        }

        return run;
    }

    private void OnEditorMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isImeComposing || _latestAnalysis.Spans.Count == 0 || !IsEnabled)
        {
            HideTokenToolTip();
            return;
        }

        var point = e.GetPosition(EditorBox);
        var pointer = EditorBox.GetPositionFromPoint(point, snapToText: false);
        if (pointer is null)
        {
            HideTokenToolTip();
            return;
        }

        var offset = GetCharOffset(EditorBox.Document, pointer);
        if (pointer.LogicalDirection == LogicalDirection.Backward && offset > 0)
        {
            offset--;
        }

        var span = FindSpanAtOffset(offset);
        if (span is null)
        {
            HideTokenToolTip();
            return;
        }

        if (Equals(span, _hoveredSpan) && (_tokenToolTip.IsOpen || _hoverTimer.IsEnabled))
        {
            return;
        }

        _pendingHoverSpan = span;
        if (_tokenToolTip.IsOpen)
        {
            ShowTokenToolTip(span);
        }
        else
        {
            _hoveredSpan = span;
            _hoverTimer.Stop();
            _hoverTimer.Start();
        }
    }

    private void OnEditorMouseLeave(object sender, System.Windows.Input.MouseEventArgs e) =>
        HideTokenToolTip();

    private void OnHoverTimerTick(object? sender, EventArgs e)
    {
        _hoverTimer.Stop();
        if (_pendingHoverSpan is not null && EditorBox.IsMouseOver)
        {
            ShowTokenToolTip(_pendingHoverSpan);
        }
    }

    private void ShowTokenToolTip(TemplateBodySpan span)
    {
        _hoveredSpan = span;
        _pendingHoverSpan = span;

        var startPointer = GetPointerForCharacter(EditorBox.Document, span.StartIndex);
        var rect = startPointer.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty || rect.Bottom < 0 || rect.Top > EditorBox.ActualHeight)
        {
            HideTokenToolTip();
            return;
        }

        _tokenToolTip.Content = BuildSpanToolTipContent(span);
        _tokenToolTip.HorizontalOffset = Math.Max(0, rect.Left);
        _tokenToolTip.VerticalOffset = rect.Bottom + 4;
        _tokenToolTip.IsOpen = true;
    }

    private void HideTokenToolTip()
    {
        _hoverTimer?.Stop();
        _hoveredSpan = null;
        _pendingHoverSpan = null;
        if (_tokenToolTip is { IsOpen: true })
        {
            _tokenToolTip.IsOpen = false;
        }
    }

    private TemplateBodySpan? FindSpanAtOffset(int offset)
    {
        foreach (var span in _latestAnalysis.Spans)
        {
            if (offset < span.StartIndex)
            {
                return null;
            }

            if (offset < span.StartIndex + span.Length)
            {
                return span;
            }
        }

        return null;
    }

    private static UIElement BuildSpanToolTipContent(TemplateBodySpan span)
    {
        var panel = new StackPanel();

        switch (span.Kind)
        {
            case TemplateBodySpanKind.Files:
            case TemplateBodySpanKind.Cwd:
            case TemplateBodySpanKind.Input:
            {
                var key = span.Kind switch
                {
                    TemplateBodySpanKind.Files => "Str_Settings_Templates_TokenTip_Files",
                    TemplateBodySpanKind.Cwd => "Str_Settings_Templates_TokenTip_Cwd",
                    _ => "Str_Settings_Templates_TokenTip_Input",
                };
                var text = new TextBlock
                {
                    Text = Loc.Get(key),
                    FontFamily = UiFontFamily,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "InfoFg");
                panel.Children.Add(text);
                break;
            }

            case TemplateBodySpanKind.Parameter when span.Parameter is { } param:
            {
                var header = new TextBlock
                {
                    FontFamily = UiFontFamily,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                };

                if (param.IsChoice)
                {
                    header.Text = Loc.Format("Str_Settings_Templates_TokenTip_Choice", param.Name, param.DefaultValue);
                    header.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    panel.Children.Add(header);

                    var optionsText = new TextBlock
                    {
                        Text = string.Join(" | ", param.Options),
                        FontFamily = MonoFontFamily,
                        FontSize = 11,
                        Margin = new Thickness(0, 4, 0, 0),
                        TextWrapping = TextWrapping.Wrap,
                    };
                    optionsText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                    panel.Children.Add(optionsText);
                }
                else if (param.HasDefault)
                {
                    header.Text = Loc.Format("Str_Settings_Templates_TokenTip_Default", param.Name, param.DefaultValue);
                    header.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    panel.Children.Add(header);
                }
                else
                {
                    header.Text = Loc.Format(
                        param.IsRequired
                            ? "Str_Settings_Templates_TokenTip_Required"
                            : "Str_Settings_Templates_TokenTip_Optional",
                        param.Name);
                    header.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    panel.Children.Add(header);
                }

                break;
            }

            case TemplateBodySpanKind.Error when span.Error is { } error:
            {
                var errText = new TextBlock
                {
                    Text = TemplateParameterErrorFormatter.Format(error),
                    FontFamily = UiFontFamily,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                };
                errText.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
                panel.Children.Add(errText);
                break;
            }
        }

        return panel;
    }

    private (int Start, int End) GetSelectionOffsets()
    {
        var doc = EditorBox.Document;
        var start = GetCharOffset(doc, EditorBox.Selection.Start);
        var end = EditorBox.Selection.IsEmpty ? start : GetCharOffset(doc, EditorBox.Selection.End);
        return start <= end ? (start, end) : (end, start);
    }

    private bool CopySelectionToClipboard()
    {
        var (start, end) = GetSelectionOffsets();
        if (end <= start || start >= _currentText.Length)
        {
            return false;
        }

        var slice = _currentText.Substring(start, Math.Min(end - start, _currentText.Length - start));
        var windowsText = slice.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        try
        {
            System.Windows.Clipboard.SetText(windowsText);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    }

    private static bool TryGetClipboardPlainText(out string text)
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText))
            {
                text = NormalizeNewLines(System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText));
                return text.Length > 0;
            }

            if (System.Windows.Clipboard.ContainsText())
            {
                text = NormalizeNewLines(System.Windows.Clipboard.GetText());
                return text.Length > 0;
            }
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Clipboard temporarily locked by another process.
        }

        text = string.Empty;
        return false;
    }

    private static string NormalizeNewLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string ExtractPlainText(FlowDocument document)
    {
        var sb = new StringBuilder();
        var cursor = document.ContentStart;
        var seenParagraph = false;

        while (cursor is not null)
        {
            switch (cursor.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var runText = cursor.GetTextInRun(LogicalDirection.Forward);
                    sb.Append(runText);
                    cursor = cursor.GetPositionAtOffset(runText.Length);
                    break;

                case TextPointerContext.ElementStart:
                    var element = cursor.GetAdjacentElement(LogicalDirection.Forward);
                    if (element is Paragraph)
                    {
                        if (seenParagraph)
                        {
                            sb.Append('\n');
                        }

                        seenParagraph = true;
                    }
                    else if (element is LineBreak)
                    {
                        sb.Append('\n');
                    }

                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                default:
                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        return sb.ToString();
    }

    private static int GetCharOffset(FlowDocument document, TextPointer target)
    {
        var offset = 0;
        var cursor = document.ContentStart;
        var seenParagraph = false;

        while (cursor is not null && cursor.CompareTo(target) < 0)
        {
            switch (cursor.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var runText = cursor.GetTextInRun(LogicalDirection.Forward);
                    var endOfRun = cursor.GetPositionAtOffset(runText.Length);
                    if (endOfRun is not null && endOfRun.CompareTo(target) >= 0)
                    {
                        offset += Math.Clamp(cursor.GetOffsetToPosition(target), 0, runText.Length);
                        return offset;
                    }

                    offset += runText.Length;
                    cursor = endOfRun;
                    break;

                case TextPointerContext.ElementStart:
                    var element = cursor.GetAdjacentElement(LogicalDirection.Forward);
                    if (element is Paragraph)
                    {
                        if (seenParagraph)
                        {
                            offset++;
                        }

                        seenParagraph = true;
                    }
                    else if (element is LineBreak)
                    {
                        offset++;
                    }

                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                default:
                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        return offset;
    }

    private static TextPointer GetPointerAtCharOffset(FlowDocument document, int targetOffset)
    {
        targetOffset = Math.Max(0, targetOffset);
        var offset = 0;
        var cursor = document.ContentStart;
        var seenParagraph = false;

        while (cursor is not null)
        {
            if (seenParagraph && offset == targetOffset && cursor.IsAtInsertionPosition)
            {
                return cursor;
            }

            switch (cursor.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var runText = cursor.GetTextInRun(LogicalDirection.Forward);
                    if (offset + runText.Length >= targetOffset)
                    {
                        return cursor.GetPositionAtOffset(targetOffset - offset) ?? cursor;
                    }

                    offset += runText.Length;
                    cursor = cursor.GetPositionAtOffset(runText.Length);
                    break;

                case TextPointerContext.ElementStart:
                    var element = cursor.GetAdjacentElement(LogicalDirection.Forward);
                    if (element is Paragraph)
                    {
                        if (seenParagraph)
                        {
                            offset++;
                        }

                        seenParagraph = true;
                        cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                        if (offset == targetOffset)
                        {
                            return cursor?.GetInsertionPosition(LogicalDirection.Forward) ?? document.ContentEnd;
                        }
                    }
                    else if (element is LineBreak)
                    {
                        offset++;
                        cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    }
                    else
                    {
                        cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    }

                    break;

                default:
                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        return document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? document.ContentEnd;
    }

    private static TextPointer GetPointerForCharacter(FlowDocument document, int charIndex)
    {
        charIndex = Math.Max(0, charIndex);
        var offset = 0;
        var cursor = document.ContentStart;
        var seenParagraph = false;

        while (cursor is not null)
        {
            switch (cursor.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var runText = cursor.GetTextInRun(LogicalDirection.Forward);
                    if (offset + runText.Length > charIndex)
                    {
                        return cursor.GetPositionAtOffset(charIndex - offset, LogicalDirection.Forward) ?? cursor;
                    }

                    offset += runText.Length;
                    cursor = cursor.GetPositionAtOffset(runText.Length);
                    break;

                case TextPointerContext.ElementStart:
                    var element = cursor.GetAdjacentElement(LogicalDirection.Forward);
                    if (element is Paragraph)
                    {
                        if (seenParagraph)
                        {
                            offset++;
                        }

                        seenParagraph = true;
                    }
                    else if (element is LineBreak)
                    {
                        offset++;
                    }

                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                default:
                    cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        return GetPointerAtCharOffset(document, charIndex);
    }

    private enum RunVisualStyle
    {
        Plain,
        BuiltIn,
        ParamRequired,
        ParamOptional,
        Error,
    }

    private readonly record struct StyledSegment(string Text, RunVisualStyle Style);

    private readonly record struct UndoSnapshot(string Text, int CaretOffset);
}
