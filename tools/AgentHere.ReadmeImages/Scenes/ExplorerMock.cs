using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>
/// A simplified Windows 11 dark-mode File Explorer window showing the sample workspace, with an optional
/// second layer for the workspace's exports folder so a scene can navigate into it.
/// </summary>
public sealed class ExplorerMock : Grid
{
    public const double WindowWidth = 900;
    public const double WindowHeight = 600;
    public const double NavigationWidth = 200;
    public const double RowHeight = 30;
    private static readonly double[] ColumnWidths = [290, 160, 140, 70];

    private static readonly Brush TabStripBrush = MockIcons.SolidBrush(0x1F, 0x1F, 0x1F);
    private static readonly Brush ToolbarBrush = MockIcons.SolidBrush(0x2C, 0x2C, 0x2C);
    private static readonly Brush ContentBrush = MockIcons.SolidBrush(0x19, 0x19, 0x19);
    private static readonly Brush FieldBrush = MockIcons.SolidBrush(0x1F, 0x1F, 0x1F);
    private static readonly Brush FieldBorderBrush = MockIcons.SolidBrush(0x35, 0x35, 0x35);
    private static readonly Brush DividerBrush = MockIcons.SolidBrush(0x2B, 0x2B, 0x2B);
    private static readonly Brush SelectedRowBrush = MockIcons.SolidBrush(0x33, 0x33, 0x33);
    private static readonly Brush HoverRowBrush = MockIcons.SolidBrush(0x2A, 0x2A, 0x2A);
    private static readonly Brush PrimaryTextBrush = MockIcons.SolidBrush(0xF2, 0xF2, 0xF2);
    private static readonly Brush SecondaryTextBrush = MockIcons.SolidBrush(0xC2, 0xC2, 0xC2);
    private static readonly Brush MutedTextBrush = MockIcons.SolidBrush(0x9A, 0x9A, 0x9A);

    private readonly List<Border> _rows = [];
    private readonly List<bool> _rowDefaultSelection = [];
    private readonly List<Border> _exportsRows = [];
    private readonly List<Border> _createdRows = [];
    private TextBlock _statusItems = null!;
    private TextBlock _statusSelection = null!;
    private readonly List<UIElement> _workspaceLayer = [];
    private readonly List<UIElement> _exportsLayer = [];

    public ExplorerMock(SceneText text)
    {
        Width = WindowWidth;
        Height = WindowHeight;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"));
        TextElement.SetFontSize(this, 12.5);
        TextElement.SetForeground(this, PrimaryTextBrush);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = ContentBrush,
            Effect = new DropShadowEffect { BlurRadius = 48, ShadowDepth = 14, Direction = 270, Opacity = 0.5, Color = Colors.Black },
        });

        var layout = new Grid();
        foreach (var height in new[] { 40d, 48d, 48d, double.NaN, 28d })
        {
            layout.RowDefinitions.Add(new RowDefinition
            {
                Height = double.IsNaN(height) ? new GridLength(1, GridUnitType.Star) : new GridLength(height),
            });
        }

        AddToRow(layout, CreateTabStrip(text), 0);
        AddToRow(layout, CreateAddressBar(text), 1);
        AddToRow(layout, CreateCommandBar(text), 2);
        AddToRow(layout, CreateBody(text), 3);
        AddToRow(layout, CreateStatusBar(text), 4);

        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderBrush = MockIcons.SolidBrush(0x3D, 0x3D, 0x3D),
            BorderThickness = new Thickness(1),
            Child = layout,
        });
    }

    public FrameworkElement GetRow(int index) => _rows[index];

    /// <summary>
    /// Switches between the workspace folder (0) and its exports folder (1). The outgoing folder fades out
    /// before the incoming one fades in, so the two listings never show through each other.
    /// </summary>
    public void SetFolderBlend(double exportsAmount)
    {
        var t = Math.Clamp(exportsAmount, 0, 1);
        var workspaceOpacity = Math.Clamp(1 - (t * 2), 0, 1);
        var exportsOpacity = Math.Clamp((t * 2) - 1, 0, 1);
        foreach (var element in _workspaceLayer)
        {
            SetLayerOpacity(element, workspaceOpacity);
        }

        foreach (var element in _exportsLayer)
        {
            SetLayerOpacity(element, exportsOpacity);
        }
    }

    public int RowCount => _rows.Count;

    /// <summary>
    /// Sets the workspace selection (<paramref name="selectedWorkspaceRow"/> null keeps the scene's default
    /// selection, otherwise only that row is selected) and the pointer-over highlight shared by both folders.
    /// </summary>
    public void SetRowState(int? selectedWorkspaceRow, int? hoveredRow)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var isSelected = selectedWorkspaceRow is null ? _rowDefaultSelection[i] : selectedWorkspaceRow == i;
            _rows[i].Background = RowBrush(isSelected, hoveredRow == i);
        }

        for (var i = 0; i < _exportsRows.Count; i++)
        {
            _exportsRows[i].Background = RowBrush(isSelected: false, hoveredRow == i);
        }
    }

    private static Brush RowBrush(bool isSelected, bool isHovered) =>
        isSelected ? SelectedRowBrush : isHovered ? HoverRowBrush : Brushes.Transparent;

    /// <summary>Fades in the exports rows one after another; <paramref name="progress"/> runs from 0 to 1.</summary>
    public void SetExportsRowsReveal(double progress)
    {
        const double stagger = 0.22;
        var span = 1 - (stagger * (_exportsRows.Count - 1));
        for (var i = 0; i < _exportsRows.Count; i++)
        {
            var local = Math.Clamp((progress - (i * stagger)) / span, 0, 1);
            var eased = 1 - Math.Pow(1 - local, 3);
            _exportsRows[i].Opacity = eased;
            _exportsRows[i].RenderTransform = new TranslateTransform(0, (1 - eased) * 6);
        }
    }

    /// <summary>
    /// Inserts the workspace rows the agent creates (they start out absent): the row opens up, pushing the rows
    /// below it down, then fades in. <paramref name="progress"/> runs from 0 (absent) to 1 (fully shown).
    /// </summary>
    public void SetCreatedRowsReveal(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        var open = 1 - Math.Pow(1 - Math.Clamp(p / 0.6, 0, 1), 3);
        var fade = Math.Clamp((p - 0.25) / 0.75, 0, 1);
        foreach (var row in _createdRows)
        {
            row.Height = RowHeight * open;
            row.Opacity = fade;
        }
    }

    public void SetWorkspaceStatus(string items, string selection)
    {
        _statusItems.Text = items;
        _statusSelection.Text = selection;
    }

    private static void SetLayerOpacity(UIElement element, double opacity)
    {
        element.Opacity = opacity;
        element.Visibility = opacity <= 0.001 ? Visibility.Hidden : Visibility.Visible;
    }

    private Grid Layered(UIElement workspace, UIElement exports)
    {
        _workspaceLayer.Add(workspace);
        _exportsLayer.Add(exports);
        SetLayerOpacity(exports, 0);
        return new Grid { Children = { workspace, exports } };
    }

    private static void AddToRow(Grid grid, UIElement element, int row)
    {
        SetRow(element, row);
        grid.Children.Add(element);
    }

    private UIElement CreateTabStrip(SceneText text)
    {
        var grid = new Grid();

        var tabContent = new Grid();
        var title = Layered(Label(text.TabTitle), Label(SceneText.ExportsFolderName));
        title.Margin = new Thickness(10, 0, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        tabContent.Children.Add(Row(MockIcons.Folder(), title));
        var close = MockIcons.Glyph(MockIcons.CloseSmall);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        tabContent.Children.Add(close);

        var tab = new Border
        {
            Width = 232,
            Height = 34,
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Background = ToolbarBrush,
            Padding = new Thickness(12, 0, 8, 0),
            Child = tabContent,
        };
        var plus = MockIcons.Glyph(MockIcons.Plus);
        plus.Margin = new Thickness(16, 0, 0, 0);
        var tabs = Row(tab, plus);
        tabs.VerticalAlignment = VerticalAlignment.Bottom;
        tabs.Margin = new Thickness(8, 0, 0, 0);
        grid.Children.Add(tabs);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var glyph in new[] { MockIcons.Minimize, MockIcons.Maximize, MockIcons.Close })
        {
            var icon = MockIcons.Glyph(glyph, thickness: 1);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            controls.Children.Add(new Grid { Width = 46, Children = { icon } });
        }

        grid.Children.Add(controls);
        return new Border { Background = TabStripBrush, CornerRadius = new CornerRadius(7, 7, 0, 0), Child = grid };
    }

    private UIElement CreateAddressBar(SceneText text)
    {
        var grid = new Grid { Margin = new Thickness(10, 0, 12, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });

        var navigation = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (glyph, enabled) in new[] { (MockIcons.Back, true), (MockIcons.Forward, false), (MockIcons.Up, true), (MockIcons.Refresh, true) })
        {
            var icon = MockIcons.Glyph(glyph, enabled ? MockIcons.GlyphBrush : MockIcons.DimGlyphBrush);
            icon.Margin = new Thickness(6, 0, 12, 0);
            navigation.Children.Add(icon);
        }

        grid.Children.Add(navigation);

        var workspaceParts = new[] { text.DriveLabel, text.ParentFolderLabel, text.FolderLabel };
        var address = Field(Layered(
            Crumbs(workspaceParts),
            Crumbs([.. workspaceParts, SceneText.ExportsFolderName])));
        address.Margin = new Thickness(6, 0, 8, 0);
        SetColumn(address, 1);
        grid.Children.Add(address);

        var searchContent = new Grid();
        searchContent.Children.Add(Layered(
            Label(text.SearchPlaceholder, MutedTextBrush),
            Label(text.ExportsSearchPlaceholder, MutedTextBrush)));
        var searchIcon = MockIcons.Glyph(MockIcons.Search, MockIcons.DimGlyphBrush);
        searchIcon.HorizontalAlignment = HorizontalAlignment.Right;
        searchContent.Children.Add(searchIcon);
        var search = Field(searchContent);
        SetColumn(search, 2);
        grid.Children.Add(search);

        return new Border { Background = ToolbarBrush, Child = grid };
    }

    private static StackPanel Crumbs(IEnumerable<string> parts)
    {
        var crumbs = Row(MockIcons.Glyph(MockIcons.Monitor));
        foreach (var part in parts)
        {
            var chevron = MockIcons.Glyph(MockIcons.ChevronRight, MockIcons.DimGlyphBrush);
            chevron.Margin = new Thickness(10, 0, 10, 0);
            crumbs.Children.Add(chevron);
            crumbs.Children.Add(Label(part));
        }

        return crumbs;
    }

    private static UIElement CreateCommandBar(SceneText text)
    {
        var newIcon = MockIcons.Glyph(MockIcons.NewItem);
        var bar = Row(
            newIcon,
            Label(text.NewLabel, margin: new Thickness(8, 0, 6, 0)),
            MockIcons.Glyph(MockIcons.ChevronDown),
            MockIcons.VerticalDivider());

        foreach (var glyph in new[] { MockIcons.Cut, MockIcons.Copy, MockIcons.Paste, MockIcons.Rename, MockIcons.Share, MockIcons.Delete })
        {
            var icon = MockIcons.Glyph(glyph);
            icon.Margin = new Thickness(0, 0, 22, 0);
            bar.Children.Add(icon);
        }

        bar.Children.Add(MockIcons.VerticalDivider());
        foreach (var (glyph, label) in new[] { (MockIcons.Sort, text.SortLabel), (MockIcons.View, text.ViewLabel) })
        {
            bar.Children.Add(MockIcons.Glyph(glyph));
            bar.Children.Add(Label(label, margin: new Thickness(8, 0, 6, 0)));
            var chevron = MockIcons.Glyph(MockIcons.ChevronDown);
            chevron.Margin = new Thickness(0, 0, 20, 0);
            bar.Children.Add(chevron);
        }

        bar.Children.Add(MockIcons.VerticalDivider());
        bar.Children.Add(MockIcons.Glyph(MockIcons.More, thickness: 2.2));
        bar.Margin = new Thickness(16, 0, 0, 0);

        var details = Row(MockIcons.Glyph(MockIcons.DetailsPane), Label(text.DetailsLabel, margin: new Thickness(8, 0, 0, 0)));
        details.HorizontalAlignment = HorizontalAlignment.Right;
        details.Margin = new Thickness(0, 0, 18, 0);

        return new Border
        {
            Background = ContentBrush,
            BorderBrush = DividerBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new Grid { Children = { bar, details } },
        };
    }

    private Grid CreateBody(SceneText text)
    {
        var body = new Grid { Background = ContentBrush };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NavigationWidth) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        body.Children.Add(CreateNavigation(text));
        var divider = new Rectangle { Fill = DividerBrush };
        SetColumn(divider, 1);
        body.Children.Add(divider);

        var list = new StackPanel { Margin = new Thickness(6, 4, 6, 0) };
        list.Children.Add(CreateHeader(text));

        var workspaceRows = new StackPanel();
        foreach (var row in text.Rows)
        {
            var element = CreateFileRow(row);
            if (row.IsCreatedByAgent)
            {
                element.ClipToBounds = true;
                _createdRows.Add(element);
            }

            _rows.Add(element);
            _rowDefaultSelection.Add(row.IsSelected);
            workspaceRows.Children.Add(element);
        }

        var exportsRows = new StackPanel();
        foreach (var row in text.ExportsRows)
        {
            var element = CreateFileRow(row);
            _exportsRows.Add(element);
            exportsRows.Children.Add(element);
        }

        list.Children.Add(Layered(workspaceRows, exportsRows));
        SetCreatedRowsReveal(0);
        SetColumn(list, 2);
        body.Children.Add(list);
        return body;
    }

    private static Border CreateFileRow(ExplorerRow row) => CreateColumns(
        [row.Name, row.Modified, row.Type, row.Size],
        height: RowHeight,
        iconFor: row,
        brushes: [PrimaryTextBrush, MutedTextBrush, MutedTextBrush, MutedTextBrush],
        background: row.IsSelected ? SelectedRowBrush : null);

    private static StackPanel CreateNavigation(SceneText text)
    {
        var panel = new StackPanel { Margin = new Thickness(4, 6, 6, 0) };
        NavEntry[] items =
        [
            new(MockIcons.Home, text.HomeLabel, MockIcons.SolidBrush(0xE8, 0xA6, 0x4C)),
            new(MockIcons.Gallery, text.GalleryLabel, MockIcons.SolidBrush(0x5B, 0xB4, 0xF0)),
            NavEntry.Separator,
            new(MockIcons.Monitor, text.DesktopLabel, MockIcons.SolidBrush(0x4C, 0xA3, 0xF5), IsPinned: true),
            new(MockIcons.Download, text.DownloadsLabel, MockIcons.SolidBrush(0x4C, 0xC2, 0x8A), IsPinned: true),
            new(MockIcons.Document, text.DocumentsLabel, MockIcons.SolidBrush(0x9F, 0xB6, 0xCD), IsPinned: true),
            new(MockIcons.Gallery, text.PicturesLabel, MockIcons.SolidBrush(0x6C, 0x9B, 0xF2), IsPinned: true),
            new(MockIcons.Music, text.MusicLabel, MockIcons.SolidBrush(0xF0, 0x7C, 0x5A), IsPinned: true),
            new(MockIcons.Video, text.VideosLabel, MockIcons.SolidBrush(0xA0, 0x7C, 0xF0), IsPinned: true),
            new(null, text.ParentFolderLabel, null, IsPinned: true),
            NavEntry.Separator,
            new(MockIcons.Monitor, text.ThisPcLabel, MockIcons.SolidBrush(0x4C, 0xA3, 0xF5), Expander: MockIcons.ChevronDown),
            new(MockIcons.Drive, text.DriveLabel, MockIcons.SolidBrush(0xB8, 0xB8, 0xB8), Expander: MockIcons.ChevronRight, Indent: 16),
        ];

        foreach (var entry in items)
        {
            if (entry.Label is null)
            {
                panel.Children.Add(new Rectangle { Height = 1, Fill = DividerBrush, Margin = new Thickness(8, 6, 8, 6) });
                continue;
            }

            var content = new Grid();
            var leading = new Grid { Width = 16, Margin = new Thickness(entry.Indent, 0, 4, 0) };
            if (entry.Expander is not null)
            {
                var expander = MockIcons.Glyph(entry.Expander, MockIcons.DimGlyphBrush);
                expander.HorizontalAlignment = HorizontalAlignment.Center;
                leading.Children.Add(expander);
            }

            var icon = entry.Glyph is null ? MockIcons.Folder() : MockIcons.Glyph(entry.Glyph, entry.Color);
            content.Children.Add(Row(leading, icon, Label(entry.Label, margin: new Thickness(10, 0, 0, 0))));
            if (entry.IsPinned)
            {
                var pin = MockIcons.Glyph(MockIcons.Pin, MockIcons.DimGlyphBrush, 1.1);
                pin.HorizontalAlignment = HorizontalAlignment.Right;
                content.Children.Add(pin);
            }

            panel.Children.Add(new Border
            {
                Height = 30,
                Padding = new Thickness(0, 0, 6, 0),
                CornerRadius = new CornerRadius(4),
                Child = content,
            });
        }

        return panel;
    }

    private static Border CreateColumns(
        string[] values,
        double height,
        ExplorerRow? iconFor,
        Brush[] brushes,
        Brush? background)
    {
        var grid = new Grid();
        for (var i = 0; i < ColumnWidths.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnWidths[i]) });
            var cell = Label(values[i], brushes[i], new Thickness(10, 0, 8, 0));
            UIElement content = cell;
            if (i == 0 && iconFor is not null)
            {
                cell.Margin = new Thickness(10, 0, 0, 0);
                var icon = iconFor.IsFolder ? MockIcons.Folder() : MockIcons.File(iconFor.Name);
                var nameRow = Row(icon, cell);
                nameRow.Margin = new Thickness(10, 0, 0, 0);
                content = nameRow;
            }

            if (i == ColumnWidths.Length - 1)
            {
                cell.HorizontalAlignment = HorizontalAlignment.Right;
            }

            SetColumn(content, i);
            grid.Children.Add(content);
        }

        return new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(4),
            Background = background ?? Brushes.Transparent,
            Child = grid,
        };
    }

    private static Grid CreateHeader(SceneText text)
    {
        var header = CreateColumns(
            [text.NameHeader, text.ModifiedHeader, text.TypeHeader, text.SizeHeader],
            height: 32,
            iconFor: null,
            brushes: [SecondaryTextBrush, SecondaryTextBrush, SecondaryTextBrush, SecondaryTextBrush],
            background: null);
        var grid = new Grid { Children = { header } };

        var offset = 0d;
        foreach (var width in ColumnWidths)
        {
            offset += width;
            grid.Children.Add(new Rectangle
            {
                Width = 1,
                Height = 22,
                Fill = DividerBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(offset - 1, 0, 0, 0),
            });
        }

        var sortCaret = MockIcons.Glyph(MockIcons.ChevronUp, MockIcons.DimGlyphBrush);
        sortCaret.HorizontalAlignment = HorizontalAlignment.Left;
        sortCaret.VerticalAlignment = VerticalAlignment.Top;
        sortCaret.Margin = new Thickness((ColumnWidths[0] / 2) - 4, -2, 0, 0);
        grid.Children.Add(sortCaret);
        return grid;
    }

    private UIElement CreateStatusBar(SceneText text)
    {
        _statusItems = Label(text.StatusItems, SecondaryTextBrush);
        _statusSelection = Label(text.StatusSelection, SecondaryTextBrush);
        var bar = Layered(
            Row(
                _statusItems,
                Label("|", MutedTextBrush, new Thickness(10, 0, 10, 0)),
                _statusSelection),
            Row(Label(text.ExportsStatusItems, SecondaryTextBrush)));
        bar.Margin = new Thickness(16, 0, 0, 0);
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        TextElement.SetFontSize(bar, 12);

        var activeView = new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = MockIcons.SolidBrush(0x3A, 0x3A, 0x3A),
            Padding = new Thickness(3),
            Child = MockIcons.Glyph(MockIcons.ListView, thickness: 1),
        };
        var tiles = MockIcons.Glyph(MockIcons.Tiles, thickness: 1);
        tiles.Margin = new Thickness(6, 0, 0, 0);
        var views = Row(activeView, tiles);
        views.HorizontalAlignment = HorizontalAlignment.Right;
        views.Margin = new Thickness(0, 0, 12, 0);

        return new Border
        {
            Background = ContentBrush,
            CornerRadius = new CornerRadius(0, 0, 7, 7),
            Child = new Grid { Children = { bar, views } },
        };
    }

    private sealed record NavEntry(
        Geometry? Glyph,
        string? Label,
        Brush? Color,
        bool IsPinned = false,
        Geometry? Expander = null,
        double Indent = 0)
    {
        public static readonly NavEntry Separator = new(null, null, null);
    }

    private static Border Field(UIElement content) => new()
    {
        Height = 32,
        CornerRadius = new CornerRadius(4),
        Background = FieldBrush,
        BorderBrush = FieldBorderBrush,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(10, 0, 10, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = content,
    };

    private static StackPanel Row(params UIElement[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        return panel;
    }

    private static TextBlock Label(string text, Brush? foreground = null, Thickness margin = default) => new()
    {
        Text = text,
        Foreground = foreground ?? PrimaryTextBrush,
        Margin = margin,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
}
