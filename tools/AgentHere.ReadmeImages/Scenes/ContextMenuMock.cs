using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>A Windows 11 dark-mode context menu for a multi-file selection, with the AgentHere entry highlighted.</summary>
public sealed class ContextMenuMock : Grid
{
    public const double MenuWidth = 300;

    private static readonly Brush MenuBrush = MockIcons.SolidBrush(0x2C, 0x2C, 0x2C);
    private static readonly Brush HighlightBrush = MockIcons.SolidBrush(0x3A, 0x3A, 0x3A);
    private static readonly Brush PressedBrush = MockIcons.SolidBrush(0x47, 0x47, 0x47);
    private static readonly Brush SeparatorBrush = MockIcons.SolidBrush(0x40, 0x40, 0x40);
    private static readonly Brush TextBrush = MockIcons.SolidBrush(0xF5, 0xF5, 0xF5);
    private static readonly Brush ShortcutBrush = MockIcons.SolidBrush(0x9A, 0x9A, 0x9A);

    public ContextMenuMock(SceneText text, ImageSource appIcon, bool opensUpward)
    {
        Width = MenuWidth;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));
        TextElement.SetFontSize(this, 13);
        TextElement.SetForeground(this, TextBrush);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = MenuBrush,
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.6, Color = Colors.Black },
        });

        var appImage = new Image { Source = appIcon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(appImage, BitmapScalingMode.HighQuality);
        _askAgentHereItem = Item(appImage, text.MenuAskAgentHere, shortcut: null, highlighted: true);
        HighlightedItem = _askAgentHereItem;

        var quickActions = CreateQuickActions(text);

        // Built-in commands form one group and third-party commands follow as their own group. The quick
        // action row sits on the edge nearest the cursor, which is the bottom when the menu opens upward.
        var items = new StackPanel();
        if (!opensUpward)
        {
            items.Children.Add(quickActions);
            items.Children.Add(Separator());
        }

        items.Children.Add(Item(MockIcons.Glyph(MockIcons.Star), text.MenuAddToFavorites, shortcut: null));
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.RotateRight), text.MenuRotateRight, shortcut: null));
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.Zip), text.MenuCompress, shortcut: null, hasSubmenu: true));
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.Link), text.MenuCopyAsPath, "Ctrl+Shift+C"));
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.Properties), text.MenuProperties, "Alt+Enter"));
        items.Children.Add(Separator());
        items.Children.Add(HighlightedItem);
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.Palette, MockIcons.SolidBrush(0xF2, 0xA6, 0x4B), 1.4), text.MenuEditWithPaint, shortcut: null));
        items.Children.Add(Separator());
        items.Children.Add(Item(MockIcons.Glyph(MockIcons.MoreOptions), text.MenuShowMoreOptions, shortcut: null));
        if (opensUpward)
        {
            items.Children.Add(Separator());
            items.Children.Add(quickActions);
        }

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = MenuBrush,
            BorderBrush = MockIcons.SolidBrush(0x48, 0x48, 0x48),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Child = items,
        });
    }

    private readonly Border _askAgentHereItem;

    public FrameworkElement HighlightedItem { get; }

    public void SetAskAgentHereState(bool highlighted, bool pressed = false)
    {
        _askAgentHereItem.Background = pressed
            ? PressedBrush
            : highlighted
                ? HighlightBrush
                : Brushes.Transparent;
    }

    private static UniformGrid CreateQuickActions(SceneText text)
    {
        var row = new UniformGrid { Columns = 5, Height = 52, Margin = new Thickness(2, 2, 2, 0) };
        (Geometry Glyph, string Label)[] actions =
        [
            (MockIcons.Cut, text.ActionCut),
            (MockIcons.Copy, text.ActionCopy),
            (MockIcons.Rename, text.ActionRename),
            (MockIcons.Share, text.ActionShare),
            (MockIcons.Delete, text.ActionDelete),
        ];

        for (var i = 0; i < actions.Length; i++)
        {
            var icon = MockIcons.Glyph(actions[i].Glyph);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var label = new TextBlock
            {
                Text = actions[i].Label,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0),
            };
            var cell = new Grid();
            cell.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } });
            if (i > 0)
            {
                cell.Children.Add(new Rectangle
                {
                    Width = 1,
                    Height = 30,
                    Fill = SeparatorBrush,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }

            row.Children.Add(cell);
        }

        return row;
    }

    private static Border Item(FrameworkElement icon, string label, string? shortcut, bool highlighted = false, bool hasSubmenu = false)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        icon.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(icon);

        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        SetColumn(text, 1);
        grid.Children.Add(text);

        FrameworkElement? trailing = hasSubmenu
            ? MockIcons.Glyph(MockIcons.ChevronRight)
            : shortcut is null
                ? null
                : new TextBlock { Text = shortcut, Foreground = ShortcutBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        if (trailing is not null)
        {
            trailing.Margin = new Thickness(12, 0, 12, 0);
            SetColumn(trailing, 2);
            grid.Children.Add(trailing);
        }

        return new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(4),
            Background = highlighted ? HighlightBrush : Brushes.Transparent,
            Child = grid,
        };
    }

    private static Rectangle Separator() => new()
    {
        Height = 1,
        Fill = SeparatorBrush,
        Margin = new Thickness(-4, 4, -4, 4),
    };
}
