using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>Simple stroke glyphs on a 16×16 grid (chevrons on 8×8) for the mock Windows chrome.</summary>
public static class MockIcons
{
    public static readonly Brush GlyphBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6)));
    public static readonly Brush DimGlyphBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x6E)));

    public static readonly Geometry Back = Parse("M13,8 L3,8 M7,4 L3,8 L7,12");
    public static readonly Geometry Forward = Parse("M3,8 L13,8 M9,4 L13,8 L9,12");
    public static readonly Geometry Up = Parse("M8,13 L8,3 M4,7 L8,3 L12,7");
    public static readonly Geometry Refresh = Parse("M13,8 A5,5 0 1 1 11.5,4.5 M11.8,1.8 L11.8,4.8 L8.8,4.8");
    public static readonly Geometry Monitor = Parse("M1.5,2.5 L14.5,2.5 L14.5,10.5 L1.5,10.5 Z M5.5,13.5 L10.5,13.5 M8,10.5 L8,13.5");
    public static readonly Geometry Search = Parse("M6.5,2 A4.5,4.5 0 1 1 6.5,11 A4.5,4.5 0 1 1 6.5,2 Z M9.8,9.8 L14,14");
    public static readonly Geometry Plus = Parse("M8,2.5 L8,13.5 M2.5,8 L13.5,8");
    public static readonly Geometry Close = Parse("M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5");
    public static readonly Geometry CloseSmall = Parse("M5,5 L11,11 M11,5 L5,11");
    public static readonly Geometry Minimize = Parse("M3,8 L13,8");
    public static readonly Geometry Maximize = Parse("M3.5,3.5 L12.5,3.5 L12.5,12.5 L3.5,12.5 Z");
    public static readonly Geometry Cut = Parse("M4.5,10 A2,2 0 1 1 4.5,14 A2,2 0 1 1 4.5,10 Z M11.5,10 A2,2 0 1 1 11.5,14 A2,2 0 1 1 11.5,10 Z M5.6,10.3 L11,2 M10.4,10.3 L5,2");
    public static readonly Geometry Copy = Parse("M5.5,5.5 L13.5,5.5 L13.5,14.5 L5.5,14.5 Z M3,11.5 L3,2.5 L10.5,2.5");
    public static readonly Geometry Paste = Parse("M3.5,3.5 L12.5,3.5 L12.5,14.5 L3.5,14.5 Z M6,1.8 L10,1.8 L10,4.8 L6,4.8 Z");
    public static readonly Geometry Rename = Parse("M2.5,4.5 L13.5,4.5 L13.5,11.5 L2.5,11.5 Z M9.5,2.5 L9.5,13.5 M8,2.5 L11,2.5 M8,13.5 L11,13.5");
    public static readonly Geometry Share = Parse("M8,10 L8,2 M5,5 L8,2 L11,5 M3,8 L3,14 L13,14 L13,8");
    public static readonly Geometry Delete = Parse("M2.5,4.5 L13.5,4.5 M6,4.5 L6,2.5 L10,2.5 L10,4.5 M4,4.5 L4.8,14 L11.2,14 L12,4.5");
    public static readonly Geometry Sort = Parse("M4.5,2.5 L4.5,13.5 M2,11 L4.5,13.5 L7,11 M11.5,13.5 L11.5,2.5 M9,5 L11.5,2.5 L14,5");
    public static readonly Geometry View = Parse("M2.5,3.5 L13.5,3.5 M2.5,8 L13.5,8 M2.5,12.5 L13.5,12.5");
    public static readonly Geometry Home = Parse("M2,7.5 L8,2.5 L14,7.5 M3.8,6 L3.8,13.5 L12.2,13.5 L12.2,6 M6.5,13.5 L6.5,9.5 L9.5,9.5 L9.5,13.5");
    public static readonly Geometry Gallery = Parse("M1.5,3 L14.5,3 L14.5,13 L1.5,13 Z M1.5,11 L5.5,7 L8.5,10 L10.5,8 L14.5,12");
    public static readonly Geometry Download = Parse("M8,2 L8,10.5 M4.5,7 L8,10.5 L11.5,7 M2.5,13.5 L13.5,13.5");
    public static readonly Geometry Document = Parse("M3.5,1.5 L9.5,1.5 L12.5,4.5 L12.5,14.5 L3.5,14.5 Z M9.5,1.5 L9.5,4.5 L12.5,4.5 M5.5,8 L10.5,8 M5.5,10.5 L10.5,10.5 M5.5,13 L8.5,13");
    public static readonly Geometry Drive = Parse("M1.5,9 L14.5,9 L14.5,13 L1.5,13 Z M1.5,9 L3.5,3.5 L12.5,3.5 L14.5,9 M11.5,11 L12,11");
    public static readonly Geometry Star = Parse("M8,1.8 L9.9,5.9 L14.3,6.3 L11,9.2 L12,13.6 L8,11.3 L4,13.6 L5,9.2 L1.7,6.3 L6.1,5.9 Z");
    public static readonly Geometry Notepad = Parse("M3.5,2.5 L12.5,2.5 L12.5,14.5 L3.5,14.5 Z M5.5,1.5 L5.5,3.5 M8,1.5 L8,3.5 M10.5,1.5 L10.5,3.5 M5.5,7 L10.5,7 M5.5,9.5 L10.5,9.5 M5.5,12 L8.5,12");
    public static readonly Geometry Zip = Parse("M3.5,1.5 L12.5,1.5 L12.5,14.5 L3.5,14.5 Z M8,1.5 L8,3 M8,4.5 L8,6 M8,7.5 L8,9 M6.8,10.5 L9.2,10.5 L9.2,13 L6.8,13 Z");
    public static readonly Geometry Link = Parse("M6,10 L10,6 M7.2,4.3 L8.6,2.9 A2.6,2.6 0 0 1 13.1,7.4 L11.7,8.8 M8.8,11.7 L7.4,13.1 A2.6,2.6 0 0 1 2.9,8.6 L4.3,7.2");
    public static readonly Geometry Properties = Parse("M10.6,1.6 A3.6,3.6 0 0 0 7.1,6.3 L1.9,11.5 A1.4,1.4 0 0 0 3.9,13.5 L9.1,8.3 A3.6,3.6 0 0 0 13.8,4.8 L11.7,6.9 L9.7,6.3 L9.1,4.3 Z");
    public static readonly Geometry MoreOptions = Parse("M8.5,2.5 L13.5,2.5 L13.5,7.5 M13.5,2.5 L7.5,8.5 M11.5,10 L11.5,13.5 L2.5,13.5 L2.5,4.5 L6,4.5");
    public static readonly Geometry NewItem = Parse("M8,1.5 A6.5,6.5 0 1 1 8,14.5 A6.5,6.5 0 1 1 8,1.5 Z M8,5 L8,11 M5,8 L11,8");
    public static readonly Geometry DetailsPane = Parse("M1.5,3 L14.5,3 L14.5,13 L1.5,13 Z M10,3 L10,13");
    public static readonly Geometry Tiles = Parse("M2.5,2.5 L13.5,2.5 L13.5,13.5 L2.5,13.5 Z");
    public static readonly Geometry ListView = Parse("M2.5,2.5 L13.5,2.5 L13.5,13.5 L2.5,13.5 Z M5,5.5 L11,5.5 M5,8 L11,8 M5,10.5 L11,10.5");
    public static readonly Geometry Pin = Parse("M9.5,2 L14,6.5 M10.5,3 L7.6,5.9 L4.8,6.3 L9.7,11.2 L10.1,8.4 L13,5.5 M7.2,8.8 L3,13");
    public static readonly Geometry Music = Parse("M6,12 L6,3.2 L13,1.8 L13,10.6 M6,12 A2,1.7 0 1 1 2,12 A2,1.7 0 1 1 6,12 Z M13,10.6 A2,1.7 0 1 1 9,10.6 A2,1.7 0 1 1 13,10.6 Z");
    public static readonly Geometry Video = Parse("M1.5,3.5 L14.5,3.5 L14.5,12.5 L1.5,12.5 Z M6.5,6 L10.5,8 L6.5,10 Z");
    public static readonly Geometry RotateRight = Parse("M12.5,8 A4.5,4.5 0 1 1 8,3.5 L11,3.5 M9.5,1.5 L11.5,3.5 L9.5,5.5");
    public static readonly Geometry Palette = Parse("M8,1.8 A6.2,6.2 0 1 0 8,14.2 C9.2,14.2 9.5,13.2 8.9,12.4 C8.3,11.6 8.8,10.6 9.8,10.6 L11.4,10.6 A2.8,2.8 0 0 0 14.2,7.8 C14.2,4.5 11.4,1.8 8,1.8 Z M4.8,8 L4.81,8 M6.5,4.8 L6.51,4.8 M10,4.6 L10.01,4.6");
    public static readonly Geometry Code = Parse("M5.5,4 L2,8 L5.5,12 M10.5,4 L14,8 L10.5,12");
    public static readonly Geometry ChevronUp = Parse("M1,5 L4,2 L7,5");
    public static readonly Geometry ChevronDown = Parse("M1,3 L4,6 L7,3");
    public static readonly Geometry More = Parse("M3,8 L3.01,8 M8,8 L8.01,8 M13,8 L13.01,8");
    public static readonly Geometry ChevronRight = Parse("M3,1 L6,4 L3,7");
    public static readonly Geometry Cursor = Parse("M0.5,0.5 L0.5,17 L4.6,13.1 L7.4,19.4 L10.1,18.2 L7.4,12 L13,12 Z");

    public static Path Glyph(Geometry data, Brush? stroke = null, double thickness = 1.2)
    {
        var size = data.Bounds.Right <= 8.5 && data.Bounds.Bottom <= 8.5 ? 8 : 16;
        return new Path
        {
            Data = data,
            Width = size,
            Height = size,
            Stretch = Stretch.None,
            Stroke = stroke ?? GlyphBrush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static FrameworkElement Folder()
    {
        var grid = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Path
        {
            Data = Parse("M1.5,4 C1.5,3.2 2.1,2.5 2.9,2.5 L6.3,2.5 L7.8,4 L13.1,4 C13.9,4 14.5,4.6 14.5,5.4 L14.5,12.6 C14.5,13.4 13.9,14 13.1,14 L2.9,14 C2.1,14 1.5,13.4 1.5,12.6 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xA8, 0x3A))),
        });
        grid.Children.Add(new Path
        {
            Data = Parse("M1.5,6.3 L14.5,6.3 L14.5,12.6 C14.5,13.4 13.9,14 13.1,14 L2.9,14 C2.1,14 1.5,13.4 1.5,12.6 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xCE, 0x5C))),
        });
        return grid;
    }

    public static FrameworkElement File(string fileName)
    {
        if (IsImage(fileName))
        {
            return ImageFile();
        }
        var grid = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Path
        {
            Data = Parse("M3.5,1.5 L9.5,1.5 L12.5,4.5 L12.5,14.5 L3.5,14.5 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE))),
            Stroke = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A))),
            StrokeThickness = 0.8,
        });
        grid.Children.Add(new Path
        {
            Data = Parse("M9.5,1.5 L9.5,4.5 L12.5,4.5"),
            Stroke = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A))),
            StrokeThickness = 0.8,
        });
        grid.Children.Add(new Path
        {
            Data = Parse("M2.5,9 L10,9 L10,12.5 L2.5,12.5 Z"),
            Fill = Freeze(new SolidColorBrush(AccentFor(fileName))),
        });
        return grid;
    }

    public static Grid TerminalApp()
    {
        var grid = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Border
        {
            Width = 15,
            Height = 13,
            CornerRadius = new CornerRadius(2.5),
            Background = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B))),
            BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A))),
            BorderThickness = new Thickness(1),
        });
        grid.Children.Add(Glyph(Parse("M4.5,5.5 L7,8 L4.5,10.5 M8.5,10.5 L11.5,10.5"), Brushes.White, 1.3));
        return grid;
    }

    public static Path MouseCursor() => new()
    {
        Data = Cursor,
        Fill = Brushes.White,
        Stroke = Brushes.Black,
        StrokeThickness = 1,
        StrokeLineJoin = PenLineJoin.Round,
        Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 4,
            ShadowDepth = 1.5,
            Direction = 300,
            Opacity = 0.45,
            Color = Colors.Black,
        },
    };

    public static Rectangle VerticalDivider(double height = 22) => new()
    {
        Width = 1,
        Height = height,
        Fill = Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A))),
        Margin = new Thickness(14, 0, 14, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Brush SolidBrush(byte r, byte g, byte b, byte a = 0xFF) =>
        Freeze(new SolidColorBrush(Color.FromArgb(a, r, g, b)));

    private static Color AccentFor(string fileName) => System.IO.Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".json" => Color.FromRgb(0xE8, 0xB3, 0x2E),
        ".ts" => Color.FromRgb(0x31, 0x78, 0xC6),
        ".md" => Color.FromRgb(0x6E, 0x7A, 0x88),
        ".html" => Color.FromRgb(0xE3, 0x5D, 0x2F),
        ".txt" => Color.FromRgb(0x9F, 0xB6, 0xCD),
        _ => Color.FromRgb(0x8C, 0x8C, 0x8C),
    };

    private static bool IsImage(string fileName) =>
        System.IO.Path.GetExtension(fileName).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp";

    private static Grid ImageFile()
    {
        var grid = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Path
        {
            Data = Parse("M2.5,2.5 L13.5,2.5 L13.5,13.5 L2.5,13.5 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0x9F, 0xEC))),
        });
        grid.Children.Add(new Path
        {
            Data = Parse("M2.5,13.5 L6.5,8 L9,11 L10.8,9 L13.5,13.5 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0xB9, 0x6A))),
        });
        grid.Children.Add(new Path
        {
            Data = Parse("M11,4.2 A1.3,1.3 0 1 1 11,6.8 A1.3,1.3 0 1 1 11,4.2 Z"),
            Fill = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0x5C))),
        });
        return grid;
    }

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
