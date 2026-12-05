using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>
/// A simplified dark Windows Terminal window running <c>pi --print</c>: an empty console while the agent works,
/// then the agent's final reply and the AgentHere shim's hold-on-exit line.
/// </summary>
public sealed class TerminalMock : Grid
{
    public const double WindowWidth = 640;
    public const double WindowHeight = 238;

    private static readonly Brush TabStripBrush = MockIcons.SolidBrush(0x20, 0x20, 0x20);
    private static readonly Brush ConsoleBrush = MockIcons.SolidBrush(0x0C, 0x0C, 0x0C);
    private static readonly Brush WindowBorderBrush = MockIcons.SolidBrush(0x3D, 0x3D, 0x3D);
    private static readonly Brush TitleBrush = MockIcons.SolidBrush(0xF2, 0xF2, 0xF2);
    private static readonly Brush OutputBrush = MockIcons.SolidBrush(0xCC, 0xCC, 0xCC);
    private static readonly Brush DarkGrayBrush = MockIcons.SolidBrush(0x76, 0x76, 0x76);
    private static readonly Brush CursorBrush = MockIcons.SolidBrush(0xCC, 0xCC, 0xCC);

    private readonly List<OutputLine> _replyLines = [];
    private readonly OutputLine _separatorLine;
    private readonly OutputLine _completionLine;
    private readonly OutputLine _promptLine;

    public TerminalMock(SceneText text)
    {
        Width = WindowWidth;
        Height = WindowHeight;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));
        TextElement.SetFontSize(this, 12.5);
        TextElement.SetForeground(this, TitleBrush);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = ConsoleBrush,
            Effect = new DropShadowEffect { BlurRadius = 44, ShadowDepth = 12, Direction = 270, Opacity = 0.55, Color = Colors.Black },
        });

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var tabStrip = CreateTabStrip();
        SetRow(tabStrip, 0);
        layout.Children.Add(tabStrip);

        var output = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
        TextElement.SetFontFamily(output, new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"));
        TextElement.SetFontSize(output, 13);

        foreach (var line in text.TerminalReply)
        {
            _replyLines.Add(AddLine(output, line, OutputBrush));
        }

        _separatorLine = AddLine(output, string.Empty, OutputBrush);
        _completionLine = AddLine(output, text.TerminalCompletion, DarkGrayBrush);
        _promptLine = AddLine(output, string.Empty, OutputBrush);

        var console = new Border { Background = ConsoleBrush, CornerRadius = new CornerRadius(0, 0, 7, 7), Child = output };
        SetRow(console, 1);
        layout.Children.Add(console);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderBrush = WindowBorderBrush,
            BorderThickness = new Thickness(1),
            Child = layout,
        });

        SetOutput(replyVisible: false, completionVisible: false, cursorVisible: true);
    }

    /// <summary>
    /// Shows the agent's reply and the shim's completion line. The text cursor follows the last printed character:
    /// the shim writes its completion line without a trailing newline, so the cursor stays at its end.
    /// </summary>
    public void SetOutput(bool replyVisible, bool completionVisible, bool cursorVisible)
    {
        foreach (var line in _replyLines)
        {
            line.SetVisible(replyVisible);
        }

        _separatorLine.SetVisible(completionVisible);
        _completionLine.SetVisible(completionVisible);
        _promptLine.SetVisible(!completionVisible);

        var cursorLine = completionVisible ? _completionLine : _promptLine;
        foreach (var line in _replyLines.Append(_separatorLine).Append(_completionLine).Append(_promptLine))
        {
            line.Cursor.Visibility = line == cursorLine && cursorVisible ? Visibility.Visible : Visibility.Hidden;
        }
    }

    private static OutputLine AddLine(StackPanel output, string text, Brush foreground)
    {
        var line = new OutputLine(text, foreground);
        output.Children.Add(line.Root);
        return line;
    }

    private static Border CreateTabStrip()
    {
        var tabContent = new Grid();
        var title = new TextBlock
        {
            Text = SceneText.TerminalTitle,
            Foreground = TitleBrush,
            Margin = new Thickness(10, 0, 24, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        tabContent.Children.Add(Row(MockIcons.TerminalApp(), title));
        var close = MockIcons.Glyph(MockIcons.CloseSmall);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        tabContent.Children.Add(close);

        var tab = new Border
        {
            Width = 268,
            Height = 34,
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Background = ConsoleBrush,
            Padding = new Thickness(12, 0, 8, 0),
            Child = tabContent,
        };

        var plus = MockIcons.Glyph(MockIcons.Plus);
        plus.Margin = new Thickness(14, 0, 0, 0);
        var dropdown = MockIcons.Glyph(MockIcons.ChevronDown);
        dropdown.Margin = new Thickness(16, 0, 0, 0);
        var tabs = Row(tab, plus, dropdown);
        tabs.VerticalAlignment = VerticalAlignment.Bottom;
        tabs.Margin = new Thickness(8, 0, 0, 0);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var glyph in new[] { MockIcons.Minimize, MockIcons.Maximize, MockIcons.Close })
        {
            var icon = MockIcons.Glyph(glyph, thickness: 1);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            controls.Children.Add(new Grid { Width = 46, Children = { icon } });
        }

        return new Border
        {
            Background = TabStripBrush,
            CornerRadius = new CornerRadius(7, 7, 0, 0),
            Child = new Grid { Children = { tabs, controls } },
        };
    }

    private static StackPanel Row(params UIElement[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        return panel;
    }

    private sealed class OutputLine
    {
        public OutputLine(string text, Brush foreground)
        {
            Root = new StackPanel { Orientation = Orientation.Horizontal, Height = 21 };
            if (text.Length > 0)
            {
                Root.Children.Add(new TextBlock { Text = text, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center });
            }

            Cursor = new Rectangle
            {
                Width = 1.6,
                Height = 16,
                Fill = CursorBrush,
                Margin = new Thickness(text.Length > 0 ? 1 : 0, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Hidden,
            };
            Root.Children.Add(Cursor);
        }

        public StackPanel Root { get; }

        public Rectangle Cursor { get; }

        public void SetVisible(bool visible) => Root.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }
}
