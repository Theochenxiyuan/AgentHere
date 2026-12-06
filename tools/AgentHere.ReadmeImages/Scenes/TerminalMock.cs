using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>
/// A simplified dark Windows Terminal window running <c>pi</c> in interactive mode:
/// compact Pi header, highlighted user prompt banner, working spinner or Markdown-styled assistant reply,
/// and the interactive bottom input box and session status footer.
/// </summary>
public sealed class TerminalMock : Grid
{
    public const double WindowWidth = 640;
    public const double WindowHeight = 328;

    private static readonly string[] SpinnerFrames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];

    private static readonly Brush TabStripBrush = MockIcons.SolidBrush(0x20, 0x20, 0x20);
    private static readonly Brush ConsoleBrush = MockIcons.SolidBrush(0x0C, 0x0C, 0x0C);
    private static readonly Brush WindowBorderBrush = MockIcons.SolidBrush(0x3D, 0x3D, 0x3D);
    private static readonly Brush TitleBrush = MockIcons.SolidBrush(0xF2, 0xF2, 0xF2);
    private static readonly Brush PromptBannerBrush = MockIcons.SolidBrush(0x1F, 0x35, 0x40);
    private static readonly Brush PromptTextBrush = MockIcons.SolidBrush(0xE8, 0xEE, 0xF2);
    private static readonly Brush OutputBrush = MockIcons.SolidBrush(0xD8, 0xD8, 0xD8);
    private static readonly Brush InlineCodeBrush = MockIcons.SolidBrush(0xC0, 0x98, 0xF8);
    private static readonly Brush HintKeyBrush = MockIcons.SolidBrush(0xC2, 0xC2, 0xC2);
    private static readonly Brush DarkGrayBrush = MockIcons.SolidBrush(0x76, 0x76, 0x76);
    private static readonly Brush SeparatorBrush = MockIcons.SolidBrush(0x52, 0x52, 0x52);
    private static readonly Brush AccentRuleBrush = MockIcons.SolidBrush(0x8E, 0x5E, 0xD4);
    private static readonly Brush SpinnerBrush = MockIcons.SolidBrush(0x9D, 0x78, 0xE6);
    private static readonly Brush CursorBrush = MockIcons.SolidBrush(0xDC, 0xDC, 0xDC);

    private static readonly Brush LogoCoralBrush = MockIcons.SolidBrush(0xE8, 0x8A, 0x73);
    private static readonly Brush LogoBlueBrush = MockIcons.SolidBrush(0x4F, 0x9E, 0xDB);
    private static readonly Brush LogoAmberBrush = MockIcons.SolidBrush(0xE6, 0xAA, 0x49);

    private readonly StackPanel _workingPanel;
    private readonly TextBlock _spinnerGlyph;
    private readonly StackPanel _replyPanel;
    private readonly Rectangle _inputCursor;
    private readonly TextBlock _usageText;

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

        var consoleGrid = new Grid();
        consoleGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        consoleGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TextElement.SetFontFamily(consoleGrid, new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"));
        TextElement.SetFontSize(consoleGrid, 12);

        // Top session area: compact Pi header, user prompt banner, working indicator / assistant reply.
        var sessionContent = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };
        sessionContent.Children.Add(CreatePiHeader());
        sessionContent.Children.Add(CreatePromptBanner(text.HeroPrompt));

        _spinnerGlyph = new TextBlock
        {
            Text = SpinnerFrames[0],
            Foreground = SpinnerBrush,
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _workingPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(2, 2, 0, 0),
            Children =
            {
                _spinnerGlyph,
                new TextBlock
                {
                    Text = text.TerminalWorking,
                    Foreground = DarkGrayBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
        sessionContent.Children.Add(_workingPanel);

        _replyPanel = CreateReplyPanel(text.TerminalReply);
        sessionContent.Children.Add(_replyPanel);

        SetRow(sessionContent, 0);
        consoleGrid.Children.Add(sessionContent);

        // Bottom interactive input box and status footer, matching Pi's interactive TUI layout.
        var footerArea = CreateBottomComposer(out _inputCursor, out _usageText);
        SetRow(footerArea, 1);
        consoleGrid.Children.Add(footerArea);

        var console = new Border
        {
            Background = ConsoleBrush,
            CornerRadius = new CornerRadius(0, 0, 7, 7),
            Child = consoleGrid,
        };
        SetRow(console, 1);
        layout.Children.Add(console);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderBrush = WindowBorderBrush,
            BorderThickness = new Thickness(1),
            Child = layout,
        });

        SetSessionState(replyVisible: false, spinnerIndex: 0, cursorVisible: true);
    }

    public void SetSessionState(bool replyVisible, int spinnerIndex, bool cursorVisible)
    {
        _workingPanel.Visibility = replyVisible ? Visibility.Collapsed : Visibility.Visible;
        _replyPanel.Visibility = replyVisible ? Visibility.Visible : Visibility.Collapsed;
        _spinnerGlyph.Text = SpinnerFrames[((spinnerIndex % SpinnerFrames.Length) + SpinnerFrames.Length) % SpinnerFrames.Length];
        _inputCursor.Visibility = cursorVisible ? Visibility.Visible : Visibility.Hidden;
        _usageText.Text = replyVisible
            ? "↑148 ↓62 0.8%/512k (auto)"
            : "↑148 ↓0 0.3%/512k (auto)";
    }

    private static Grid CreatePiHeader()
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var logo = CreatePiLogo();
        logo.Margin = new Thickness(0, 1, 10, 0);
        logo.VerticalAlignment = VerticalAlignment.Top;
        SetColumn(logo, 0);
        header.Children.Add(logo);

        var hints = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        AddHint(hints.Inlines, "escape", "interrupt");
        AddHintSeparator(hints.Inlines);
        AddHint(hints.Inlines, "ctrl+c/ctrl+d", "clear/exit");
        AddHintSeparator(hints.Inlines);
        AddHint(hints.Inlines, "/", "commands");
        AddHintSeparator(hints.Inlines);
        AddHint(hints.Inlines, "!", "bash");

        var textStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "v1.8.0", Foreground = DarkGrayBrush, FontSize = 11.5 },
                hints,
            },
        };
        SetColumn(textStack, 1);
        header.Children.Add(textStack);
        return header;
    }

    private static Canvas CreatePiLogo()
    {
        const double cell = 5.5;
        var canvas = new Canvas { Width = cell * 4, Height = cell * 4 };
        (int Col, int Row, Brush Brush)[] pixels =
        [
            (0, 0, LogoCoralBrush),
            (1, 0, LogoCoralBrush),
            (2, 0, LogoCoralBrush),
            (2, 1, LogoCoralBrush),
            (0, 1, LogoBlueBrush),
            (0, 2, LogoBlueBrush),
            (1, 2, LogoBlueBrush),
            (0, 3, LogoBlueBrush),
            (3, 2, LogoAmberBrush),
            (3, 3, LogoAmberBrush),
        ];

        foreach (var (col, row, brush) in pixels)
        {
            var rect = new Rectangle { Width = cell, Height = cell, Fill = brush };
            Canvas.SetLeft(rect, col * cell);
            Canvas.SetTop(rect, row * cell);
            canvas.Children.Add(rect);
        }

        return canvas;
    }

    private static Border CreatePromptBanner(string prompt) =>
        new()
        {
            Background = PromptBannerBrush,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 10, 0, 8),
            Child = new TextBlock
            {
                Text = prompt,
                Foreground = PromptTextBrush,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18,
            },
        };

    private static StackPanel CreateReplyPanel(IReadOnlyList<string> lines)
    {
        var panel = new StackPanel { Margin = new Thickness(2, 0, 0, 0) };
        foreach (var line in lines)
        {
            if (string.IsNullOrEmpty(line))
            {
                panel.Children.Add(new Border { Height = 6 });
                continue;
            }

            var block = new TextBlock
            {
                Foreground = OutputBrush,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18.5,
            };
            AppendMarkdownInlineSpans(block.Inlines, line);
            panel.Children.Add(block);
        }

        return panel;
    }

    private static StackPanel CreateBottomComposer(out Rectangle inputCursor, out TextBlock usageText)
    {
        inputCursor = new Rectangle
        {
            Width = 6.5,
            Height = 14,
            Fill = CursorBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var inputRow = new Grid
        {
            Height = 26,
            Margin = new Thickness(6, 0, 6, 0),
            Children = { inputCursor },
        };

        usageText = new TextBlock
        {
            Foreground = DarkGrayBrush,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var modelText = new TextBlock
        {
            Text = LauncherPreviewFactory.HeroModelId + " • medium",
            Foreground = DarkGrayBrush,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var statusRow = new Grid { Margin = new Thickness(0, 1, 0, 0) };
        statusRow.Children.Add(usageText);
        statusRow.Children.Add(modelText);

        var footer = new StackPanel
        {
            Margin = new Thickness(8, 4, 8, 6),
            Children =
            {
                new TextBlock
                {
                    Text = SceneText.WorkspaceDirectory,
                    Foreground = DarkGrayBrush,
                    FontSize = 11,
                },
                statusRow,
            },
        };

        return new StackPanel
        {
            Margin = new Thickness(6, 0, 6, 0),
            Children =
            {
                new Border { Height = 1, Background = AccentRuleBrush },
                inputRow,
                new Border { Height = 1, Background = AccentRuleBrush },
                footer,
            },
        };
    }

    private static void AppendMarkdownInlineSpans(InlineCollection inlines, string line)
    {
        var start = 0;
        var inCode = false;
        while (start < line.Length)
        {
            var tick = line.IndexOf('`', start);
            if (tick < 0)
            {
                inlines.Add(new Run(line[start..]) { Foreground = inCode ? InlineCodeBrush : OutputBrush });
                break;
            }

            if (tick > start)
            {
                inlines.Add(new Run(line[start..tick]) { Foreground = inCode ? InlineCodeBrush : OutputBrush });
            }

            inCode = !inCode;
            start = tick + 1;
        }
    }

    private static void AddHint(InlineCollection inlines, string key, string label)
    {
        inlines.Add(new Run(key) { Foreground = DarkGrayBrush });
        inlines.Add(new Run(" " + label) { Foreground = HintKeyBrush });
    }

    private static void AddHintSeparator(InlineCollection inlines) =>
        inlines.Add(new Run(" · ") { Foreground = SeparatorBrush });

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
}
