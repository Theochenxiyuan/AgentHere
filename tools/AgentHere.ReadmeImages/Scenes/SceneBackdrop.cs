using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentHere.ReadmeImages.Scenes;

internal static class SceneBackdrop
{
    private const double CornerRadius = 18;

    public static Grid Wrap(UIElement content, Thickness padding)
    {
        var root = new Grid();
        TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
        root.Children.Add(Layer(CreateBaseBrush()));
        root.Children.Add(Layer(Glow(Color.FromArgb(0x70, 0x4F, 0x6B, 0xD8), new Point(0.18, 0.05), 0.75)));
        root.Children.Add(Layer(Glow(Color.FromArgb(0x38, 0xD9, 0x87, 0x57), new Point(0.95, 1.0), 0.6)));
        root.Children.Add(new Border { Padding = padding, Child = content });
        return root;
    }

    /// <summary>The backdrop's base gradient, also used to fill the rounded corners of formats without alpha.</summary>
    public static LinearGradientBrush CreateBaseBrush() => new(
        [
            new GradientStop(Color.FromRgb(0x1D, 0x27, 0x45), 0),
            new GradientStop(Color.FromRgb(0x12, 0x16, 0x24), 0.55),
            new GradientStop(Color.FromRgb(0x0C, 0x0E, 0x16), 1),
        ],
        new Point(0, 0),
        new Point(1, 1));

    private static Border Layer(Brush brush) => new()
    {
        CornerRadius = new System.Windows.CornerRadius(CornerRadius),
        Background = brush,
    };

    private static RadialGradientBrush Glow(Color color, Point center, double radius) => new()
    {
        Center = center,
        GradientOrigin = center,
        RadiusX = radius,
        RadiusY = radius,
        GradientStops =
        [
            new GradientStop(color, 0),
            new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
        ],
    };
}
