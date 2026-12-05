using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AgentHere.Desktop.Shell;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>
/// Animated hero scene showing the real AgentHere flow: right-clicking selected photos in a centered
/// File Explorer window, clicking "Ask Agent Here", typing a prompt in the launcher that appears directly above
/// the cursor, sending it to Pi as a one-shot Print task, watching the exports folder appear while the agent works
/// and the terminal print its reply, then opening the new folder to find the converted files.
/// </summary>
internal sealed class HeroAnimationScene
{
    public const int Fps = 24;
    public const double DurationSeconds = 13.2;
    public static int TotalFrames => (int)Math.Round(DurationSeconds * Fps);

    private const double SceneWidth = 1080;
    private const double MinSceneHeight = 720;
    private const double ExplorerTop = 44;
    private const double SceneEdge = 40;
    private const double LauncherShadowMargin = 18;
    private const double CursorOffsetAbove = 14;
    private const int ExportsRowIndex = 0;

    private const double CursorMoveToFileEnd = 0.48;
    private const double RightClickTime = 0.52;
    private const double MenuOpenStart = 0.66;
    private const double MenuOpenEnd = 0.90;
    private const double CursorToMenuStart = 0.94;
    private const double CursorToMenuEnd = 1.46;
    private const double MenuHoverTime = 1.30;
    private const double MenuClickTime = 1.54;
    private const double MenuFadeStart = 1.72;
    private const double MenuFadeEnd = 1.92;
    private const double LauncherOpenStart = 1.80;
    private const double LauncherOpenEnd = 2.18;
    private const double TypingStart = 2.28;
    private const double TypingEnd = 4.30;
    private const double CursorToSendStart = 4.84;
    private const double CursorToSendEnd = 5.26;
    private const double SendClickTime = 5.34;
    private const double LauncherCloseStart = 5.46;
    private const double LauncherCloseEnd = 5.68;

    private const double CursorToWatchStart = 5.64;
    private const double CursorToWatchEnd = 6.24;
    private const double TerminalOpenStart = 5.80;
    private const double TerminalOpenEnd = 6.08;
    private const double ExportsFolderAppearStart = 6.90;
    private const double ExportsFolderAppearEnd = 7.14;
    private const double TerminalReplyTime = 7.90;
    private const double TerminalCompletionTime = 8.14;
    private const double TerminalCloseStart = 9.90;
    private const double TerminalCloseEnd = 10.10;

    private const double CursorToExportsStart = 9.98;
    private const double CursorToExportsEnd = 10.50;
    private const double ExportsFirstClickTime = 10.62;
    private const double ExportsSecondClickTime = 10.80;
    private const double NavigateStart = 10.86;
    private const double NavigateEnd = 10.98;
    private const double ExportsRevealStart = 10.94;
    private const double ExportsRevealEnd = 11.42;

    private const double CursorReturnStart = 12.30;
    private const double CursorReturnEnd = 13.00;
    private const double LoopResetStart = 12.56;
    private const double LoopResetEnd = 12.86;
    private static readonly Brush CaretBrush = MockIcons.SolidBrush(0xF0, 0xF0, 0xF0);
    private static readonly Brush RippleStrokeBrush = MockIcons.SolidBrush(0xE8, 0xF0, 0xFF);
    private static readonly Brush RippleFillBrush = MockIcons.SolidBrush(0x9E, 0xC4, 0xFF, 0x38);

    private readonly SceneText _text;
    private readonly FrameworkElement _root;
    private readonly Canvas _canvas;
    private readonly ExplorerMock _explorer;
    private readonly ContextMenuMock _menu;
    private readonly ScaleTransform _menuScale;
    private readonly TerminalMock _terminal;
    private readonly ScaleTransform _terminalScale;
    private readonly LauncherPreviewHandle _launcherHandle;
    private readonly Grid _launcherHost;
    private readonly ScaleTransform _launcherScale;
    private readonly TranslateTransform _launcherTranslate;
    private readonly ScaleTransform _sendButtonScale;
    private readonly Rectangle _caret;
    private readonly Ellipse _ripple;
    private readonly UIElement _cursor;

    private readonly Point _cursorRestPoint;
    private readonly Point _rightClickPoint;
    private readonly Point _menuItemPoint;
    private readonly Point _sendButtonPoint;
    private readonly Point _cursorWatchPoint;
    private readonly Point _exportsRowPoint;
    private readonly Rect _launcherBounds;
    private readonly Rect _terminalBounds;
    private readonly (double Time, Point Origin)[] _clicks;

    private int _renderedPromptLength = -1;

    private HeroAnimationScene(SceneText text, LauncherPreviewFactory launchers)
    {
        _text = text;

        var canvas = new Canvas { Width = SceneWidth, Height = MinSceneHeight };
        _root = SceneBackdrop.Wrap(canvas, new Thickness(0));

        _explorer = new ExplorerMock(text);
        var explorerLeft = Math.Round((SceneWidth - ExplorerMock.WindowWidth) / 2);
        Place(canvas, _explorer, explorerLeft, ExplorerTop);
        PngRenderer.Layout(_root);

        _canvas = canvas;
        var row = RowBounds(text.RightClickedRowIndex);
        _rightClickPoint = new Point(row.X + 120, row.Y + (row.Height / 2));
        _cursorRestPoint = new Point(_rightClickPoint.X + 210, _rightClickPoint.Y + 120);

        // The exports row has no height until the agent creates the folder; it then opens in place.
        var exportsRow = RowBounds(ExportsRowIndex);
        _exportsRowPoint = new Point(exportsRow.X + 70, exportsRow.Y + (ExplorerMock.RowHeight / 2));

        // The terminal opens over the lower right of Explorer, leaving the exports row in view.
        _terminal = new TerminalMock(text);
        var terminalLeft = Math.Round(((SceneWidth - TerminalMock.WindowWidth) / 2) + 70);
        var terminalTop = Math.Round(ExplorerTop + ExplorerMock.WindowHeight - TerminalMock.WindowHeight - 40);
        _terminalBounds = new Rect(terminalLeft, terminalTop, TerminalMock.WindowWidth, TerminalMock.WindowHeight);
        _terminalScale = new ScaleTransform(1, 1);
        _terminal.RenderTransformOrigin = new Point(0.5, 0.5);
        _terminal.RenderTransform = _terminalScale;
        Place(canvas, _terminal, terminalLeft, terminalTop);
        _cursorWatchPoint = new Point(terminalLeft + TerminalMock.WindowWidth + 26, terminalTop + 96);

        _menu = new ContextMenuMock(text, AppIconFactory.CreateWpfIcon(64), opensUpward: false);
        _menu.SetAskAgentHereState(highlighted: false);
        _menuScale = new ScaleTransform(1, 1);
        _menu.RenderTransformOrigin = new Point(0, 0);
        _menu.RenderTransform = _menuScale;
        PngRenderer.Layout(_menu);
        Place(canvas, _menu, _rightClickPoint.X, _rightClickPoint.Y);
        canvas.Height = Math.Max(MinSceneHeight, Math.Ceiling(_rightClickPoint.Y + _menu.DesiredSize.Height + SceneEdge));
        PngRenderer.Layout(_root);

        var item = _menu.HighlightedItem;
        var itemTop = item.TranslatePoint(new Point(0, 0), canvas);
        var itemCenterY = itemTop.Y + (item.ActualHeight / 2);
        _menuItemPoint = new Point(SceneWidth / 2, itemCenterY);

        _launcherHandle = launchers.CreateHandle(new LauncherPreviewState(
            SceneText.WorkspaceDirectory,
            SceneText.HeroSelectedPaths,
            text.HeroPrompt,
            TargetId: "pi",
            LaunchModeId: "print",
            ModelId: LauncherPreviewFactory.HeroModelId,
            text.Templates));
        PngRenderer.Layout(_launcherHandle.Root);

        _caret = new Rectangle
        {
            Width = 1.6,
            Height = 19,
            RadiusX = 0.8,
            RadiusY = 0.8,
            Fill = CaretBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        _launcherHost = new Grid
        {
            RenderTransformOrigin = new Point(0.5, 0.85),
            Children = { _launcherHandle.Root, _caret },
        };
        _launcherScale = new ScaleTransform(1, 1);
        _launcherTranslate = new TranslateTransform(0, 0);
        var launcherGroup = new TransformGroup();
        launcherGroup.Children.Add(_launcherScale);
        launcherGroup.Children.Add(_launcherTranslate);
        _launcherHost.RenderTransform = launcherGroup;

        // Match the app's default CursorAbove placement, horizontally centered on the clicked item.
        var launcherWidth = _launcherHandle.Root.DesiredSize.Width;
        var launcherHeight = _launcherHandle.Root.DesiredSize.Height;
        var launcherLeft = Math.Clamp(
            _menuItemPoint.X - (launcherWidth / 2),
            SceneEdge - LauncherShadowMargin,
            SceneWidth - SceneEdge - launcherWidth + LauncherShadowMargin);
        var launcherTop = Math.Clamp(
            _menuItemPoint.Y - launcherHeight + LauncherShadowMargin - CursorOffsetAbove,
            SceneEdge - LauncherShadowMargin,
            canvas.Height - SceneEdge - launcherHeight + LauncherShadowMargin);
        Place(canvas, _launcherHost, launcherLeft, launcherTop);
        _launcherBounds = new Rect(
            launcherLeft + LauncherShadowMargin,
            launcherTop + LauncherShadowMargin,
            launcherWidth - (LauncherShadowMargin * 2),
            launcherHeight - (LauncherShadowMargin * 2));
        PngRenderer.Layout(_root);

        var sendButton = _launcherHandle.Window.PreviewSendButton;
        _sendButtonScale = new ScaleTransform(1, 1);
        sendButton.RenderTransformOrigin = new Point(0.5, 0.5);
        sendButton.RenderTransform = _sendButtonScale;
        var sendTopLeft = sendButton.TranslatePoint(new Point(0, 0), canvas);
        _sendButtonPoint = new Point(
            sendTopLeft.X + (sendButton.ActualWidth * 0.52),
            sendTopLeft.Y + (sendButton.ActualHeight * 0.52));

        _clicks =
        [
            (RightClickTime, _rightClickPoint),
            (MenuClickTime, _menuItemPoint),
            (SendClickTime, _sendButtonPoint),
            (ExportsFirstClickTime, _exportsRowPoint),
            (ExportsSecondClickTime, _exportsRowPoint),
        ];

        _ripple = new Ellipse
        {
            Width = 10,
            Height = 10,
            Stroke = RippleStrokeBrush,
            StrokeThickness = 1.8,
            Fill = RippleFillBrush,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Place(canvas, _ripple, 0, 0);

        _cursor = MockIcons.MouseCursor();
        Place(canvas, _cursor, _cursorRestPoint.X, _cursorRestPoint.Y);

        SetFrame(0);
    }

    public FrameworkElement Root => _root;

    public static HeroAnimationScene Create(SceneText text, LauncherPreviewFactory launchers) =>
        new(text, launchers);

    public void SetFrame(int frameIndex)
    {
        var time = (double)frameIndex / Fps;

        UpdateContextMenu(time);
        UpdateLauncher(time);
        UpdatePromptAndCaret(time);
        UpdateSendButton(time);
        UpdateTerminal(time);
        var cursor = UpdateCursor(time);
        UpdateExplorer(time, cursor);
        UpdateClickRipple(time);
    }

    private void UpdateContextMenu(double time)
    {
        if (time < MenuOpenStart || time >= MenuFadeEnd)
        {
            _menu.Opacity = 0;
            _menuScale.ScaleX = 0.95;
            _menuScale.ScaleY = 0.95;
            _menu.SetAskAgentHereState(highlighted: false);
            return;
        }

        if (time < MenuOpenEnd)
        {
            var p = EaseOutCubic((time - MenuOpenStart) / (MenuOpenEnd - MenuOpenStart));
            _menu.Opacity = p;
            var s = Lerp(0.95, 1.0, p);
            _menuScale.ScaleX = s;
            _menuScale.ScaleY = s;
        }
        else if (time >= MenuFadeStart)
        {
            var p = EaseInOutCubic((time - MenuFadeStart) / (MenuFadeEnd - MenuFadeStart));
            _menu.Opacity = 1.0 - p;
            var s = Lerp(1.0, 0.98, p);
            _menuScale.ScaleX = s;
            _menuScale.ScaleY = s;
        }
        else
        {
            _menu.Opacity = 1.0;
            _menuScale.ScaleX = 1.0;
            _menuScale.ScaleY = 1.0;
        }

        var isPressed = time >= MenuClickTime && time < MenuClickTime + 0.16;
        var isHighlighted = time >= MenuHoverTime;
        _menu.SetAskAgentHereState(highlighted: isHighlighted, pressed: isPressed);
    }

    private void UpdateLauncher(double time)
    {
        if (time < LauncherOpenStart || time >= LauncherCloseEnd)
        {
            _launcherHost.Opacity = 0;
            _launcherScale.ScaleX = 0.96;
            _launcherScale.ScaleY = 0.96;
            _launcherTranslate.Y = 10;
            return;
        }

        if (time < LauncherOpenEnd)
        {
            var p = EaseOutCubic((time - LauncherOpenStart) / (LauncherOpenEnd - LauncherOpenStart));
            _launcherHost.Opacity = p;
            var s = Lerp(0.96, 1.0, p);
            _launcherScale.ScaleX = s;
            _launcherScale.ScaleY = s;
            _launcherTranslate.Y = Lerp(10, 0, p);
        }
        else if (time >= LauncherCloseStart)
        {
            var p = EaseInCubic((time - LauncherCloseStart) / (LauncherCloseEnd - LauncherCloseStart));
            _launcherHost.Opacity = 1.0 - p;
            var s = Lerp(1.0, 0.97, p);
            _launcherScale.ScaleX = s;
            _launcherScale.ScaleY = s;
            _launcherTranslate.Y = Lerp(0, -10, p);
        }
        else
        {
            _launcherHost.Opacity = 1.0;
            _launcherScale.ScaleX = 1.0;
            _launcherScale.ScaleY = 1.0;
            _launcherTranslate.Y = 0;
        }
    }

    private void UpdatePromptAndCaret(double time)
    {
        var fullPrompt = _text.HeroPrompt;
        int targetLength;
        if (time < TypingStart)
        {
            targetLength = 0;
        }
        else if (time >= TypingEnd)
        {
            targetLength = fullPrompt.Length;
        }
        else
        {
            var linear = (time - TypingStart) / (TypingEnd - TypingStart);
            var curved = (linear * 0.85) + (EaseInOutSine(linear) * 0.15);
            targetLength = Math.Clamp((int)Math.Round(curved * fullPrompt.Length), 0, fullPrompt.Length);
        }

        if (targetLength != _renderedPromptLength)
        {
            _renderedPromptLength = targetLength;
            _launcherHandle.Window.SetPreviewPrompt(fullPrompt[..targetLength]);
            _root.UpdateLayout();
        }

        var showCaret = time >= LauncherOpenEnd - 0.06 && time < SendClickTime;
        if (!showCaret)
        {
            _caret.Visibility = Visibility.Collapsed;
            return;
        }

        var caretRect = _launcherHandle.Window.GetPreviewCaretRect();
        if (caretRect.IsEmpty)
        {
            _caret.Visibility = Visibility.Collapsed;
            return;
        }

        var isActivelyTyping = time >= TypingStart && time <= TypingEnd;
        var caretOpacity = isActivelyTyping
            ? 1.0
            : (Math.Sin((time - TypingEnd) * Math.PI * 2.2) >= -0.15 ? 0.92 : 0.0);

        var caretOrigin = _launcherHandle.Root.TranslatePoint(new Point(caretRect.X, caretRect.Y), _launcherHost);
        _caret.Visibility = caretOpacity > 0 ? Visibility.Visible : Visibility.Collapsed;
        _caret.Opacity = caretOpacity;
        _caret.Height = Math.Max(16, caretRect.Height - 2);
        _caret.Margin = new Thickness(caretOrigin.X + 1.0, caretOrigin.Y + 1, 0, 0);
    }

    private void UpdateSendButton(double time)
    {
        const double pressDuration = 0.22;
        if (time < SendClickTime || time >= SendClickTime + pressDuration)
        {
            _sendButtonScale.ScaleX = 1.0;
            _sendButtonScale.ScaleY = 1.0;
            return;
        }

        var p = (time - SendClickTime) / pressDuration;
        var dip = Math.Sin(p * Math.PI);
        var scale = 1.0 - (0.055 * dip);
        _sendButtonScale.ScaleX = scale;
        _sendButtonScale.ScaleY = scale;
    }

    private void UpdateTerminal(double time)
    {
        if (time < TerminalOpenStart || time >= TerminalCloseEnd)
        {
            _terminal.Opacity = 0;
            _terminal.Visibility = Visibility.Hidden;
            return;
        }

        _terminal.Visibility = Visibility.Visible;
        double scale;
        if (time < TerminalOpenEnd)
        {
            var p = EaseOutCubic((time - TerminalOpenStart) / (TerminalOpenEnd - TerminalOpenStart));
            _terminal.Opacity = p;
            scale = Lerp(0.96, 1.0, p);
        }
        else if (time >= TerminalCloseStart)
        {
            var p = EaseInCubic((time - TerminalCloseStart) / (TerminalCloseEnd - TerminalCloseStart));
            _terminal.Opacity = 1.0 - p;
            scale = Lerp(1.0, 0.97, p);
        }
        else
        {
            _terminal.Opacity = 1.0;
            scale = 1.0;
        }

        _terminalScale.ScaleX = scale;
        _terminalScale.ScaleY = scale;

        // pi --print stays silent while the agent works and writes its whole reply once the task finishes.
        // Windows Terminal blinks its cursor every 530 ms while focused.
        var cursorVisible = (int)((time - TerminalOpenEnd) / 0.53) % 2 == 0 || time < TerminalOpenEnd;
        _terminal.SetOutput(
            replyVisible: time >= TerminalReplyTime,
            completionVisible: time >= TerminalCompletionTime,
            cursorVisible);
    }

    private Point UpdateCursor(double time)
    {
        Point pos;
        if (time < CursorMoveToFileEnd)
        {
            pos = Lerp(_cursorRestPoint, _rightClickPoint, EaseInOutCubic(time / CursorMoveToFileEnd));
        }
        else if (time < CursorToMenuStart)
        {
            pos = _rightClickPoint;
        }
        else if (time < CursorToMenuEnd)
        {
            pos = Lerp(_rightClickPoint, _menuItemPoint, Progress(time, CursorToMenuStart, CursorToMenuEnd));
        }
        else if (time < CursorToSendStart)
        {
            // Cursor stays naturally beneath the launcher that popped up right above it.
            pos = _menuItemPoint;
        }
        else if (time < CursorToSendEnd)
        {
            pos = Lerp(_menuItemPoint, _sendButtonPoint, Progress(time, CursorToSendStart, CursorToSendEnd));
        }
        else if (time < CursorToWatchStart)
        {
            pos = _sendButtonPoint;
        }
        else if (time < CursorToWatchEnd)
        {
            pos = Lerp(_sendButtonPoint, _cursorWatchPoint, Progress(time, CursorToWatchStart, CursorToWatchEnd));
        }
        else if (time < CursorToExportsStart)
        {
            pos = _cursorWatchPoint;
        }
        else if (time < CursorToExportsEnd)
        {
            pos = Lerp(_cursorWatchPoint, _exportsRowPoint, Progress(time, CursorToExportsStart, CursorToExportsEnd));
        }
        else if (time < CursorReturnStart)
        {
            pos = _exportsRowPoint;
        }
        else if (time < CursorReturnEnd)
        {
            pos = Lerp(_exportsRowPoint, _cursorRestPoint, Progress(time, CursorReturnStart, CursorReturnEnd));
        }
        else
        {
            pos = _cursorRestPoint;
        }

        Canvas.SetLeft(_cursor, pos.X);
        Canvas.SetTop(_cursor, pos.Y);
        return pos;
    }

    private void UpdateExplorer(double time, Point cursor)
    {
        double exportsAmount;
        if (time < NavigateStart)
        {
            exportsAmount = 0;
        }
        else if (time < LoopResetStart)
        {
            exportsAmount = Progress(time, NavigateStart, NavigateEnd);
        }
        else
        {
            exportsAmount = 1 - Progress(time, LoopResetStart, LoopResetEnd);
        }

        _explorer.SetFolderBlend(exportsAmount);
        _explorer.SetExportsRowsReveal(Math.Clamp((time - ExportsRevealStart) / (ExportsRevealEnd - ExportsRevealStart), 0, 1));

        // The loop reset starts while the exports folder is showing, so removing the created row there is unseen.
        var folderCreated = time >= ExportsFolderAppearStart && time < LoopResetStart;
        _explorer.SetCreatedRowsReveal(folderCreated
            ? Math.Clamp((time - ExportsFolderAppearStart) / (ExportsFolderAppearEnd - ExportsFolderAppearStart), 0, 1)
            : 0);

        int? selectedRow = time >= ExportsFirstClickTime && time < LoopResetStart ? ExportsRowIndex : null;
        _explorer.SetWorkspaceStatus(
            folderCreated ? _text.StatusItemsWithExports : _text.StatusItems,
            selectedRow is null ? _text.StatusSelection : _text.StatusSingleSelection);

        _root.UpdateLayout();
        _explorer.SetRowState(selectedRow, HoveredRow(time, cursor));
    }

    private Rect RowBounds(int index)
    {
        var row = _explorer.GetRow(index);
        return new Rect(row.TranslatePoint(new Point(0, 0), _canvas), row.RenderSize);
    }

    private int? HoveredRow(double time, Point cursor)
    {
        // Explorer does not track the pointer while its context menu is open or another window covers it.
        if (time >= RightClickTime && time < MenuFadeEnd)
        {
            return null;
        }

        if ((_launcherHost.Opacity > 0.5 && _launcherBounds.Contains(cursor))
            || (_terminal.Opacity > 0.5 && _terminalBounds.Contains(cursor)))
        {
            return null;
        }

        for (var i = 0; i < _explorer.RowCount; i++)
        {
            var bounds = RowBounds(i);
            if (bounds.Height > 0 && bounds.Contains(cursor))
            {
                return i;
            }
        }

        return null;
    }

    private void UpdateClickRipple(double time)
    {
        const double rippleDuration = 0.28;

        (double Time, Point Origin)? active = null;
        foreach (var click in _clicks)
        {
            if (time >= click.Time && time < click.Time + rippleDuration)
            {
                active = click;
            }
        }

        if (active is not { } current)
        {
            _ripple.Opacity = 0;
            return;
        }

        var p = EaseOutCubic((time - current.Time) / rippleDuration);
        var radius = Lerp(5, 22, p);
        var diameter = radius * 2;
        _ripple.Width = diameter;
        _ripple.Height = diameter;
        _ripple.Opacity = (1.0 - p) * 0.85;
        Canvas.SetLeft(_ripple, current.Origin.X - radius);
        Canvas.SetTop(_ripple, current.Origin.Y - radius);
    }

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }

    private static double Progress(double time, double start, double end) => EaseInOutCubic((time - start) / (end - start));

    private static double Lerp(double a, double b, double t) => a + ((b - a) * t);

    private static Point Lerp(Point a, Point b, double t) => new(Lerp(a.X, b.X, t), Lerp(a.Y, b.Y, t));

    private static double EaseOutCubic(double t)
    {
        var c = Math.Clamp(t, 0, 1);
        var inv = 1.0 - c;
        return 1.0 - (inv * inv * inv);
    }

    private static double EaseInCubic(double t)
    {
        var c = Math.Clamp(t, 0, 1);
        return c * c * c;
    }

    private static double EaseInOutCubic(double t)
    {
        var c = Math.Clamp(t, 0, 1);
        return c < 0.5
            ? 4 * c * c * c
            : 1 - (Math.Pow((-2 * c) + 2, 3) / 2);
    }

    private static double EaseInOutSine(double t)
    {
        var c = Math.Clamp(t, 0, 1);
        return -(Math.Cos(Math.PI * c) - 1) / 2;
    }
}
