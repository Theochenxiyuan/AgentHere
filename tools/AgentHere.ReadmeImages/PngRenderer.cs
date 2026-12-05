using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHere.ReadmeImages;

internal static class PngRenderer
{
    public static void Save(FrameworkElement scene, string path, double scale)
    {
        Layout(scene);

        var pixelWidth = (int)Math.Ceiling(scene.ActualWidth * scale);
        var pixelHeight = (int)Math.Ceiling(scene.ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(scene);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    public static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
    }
}
