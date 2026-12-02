using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHere.Desktop.Shell;

internal static partial class AppIconFactory
{
    public static Icon CreateDrawingIcon(int size = 32)
    {
        using var bitmap = RenderBitmap(size);
        var handle = bitmap.GetHicon();
        try
        {
            using var source = Icon.FromHandle(handle);
            return (Icon)source.Clone();
        }
        finally
        {
            _ = DestroyIcon(handle);
        }
    }

    public static ImageSource CreateWpfIcon(int size = 32)
    {
        using var bitmap = RenderBitmap(size);
        var hBitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            _ = DeleteObject(hBitmap);
        }
    }

    private static Bitmap RenderBitmap(int size)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.Clear(System.Drawing.Color.Transparent);

        var inset = Math.Max(1f, size * 0.04f);
        var rect = new RectangleF(inset, inset, size - (inset * 2f), size - (inset * 2f));
        var radius = size * 0.24f;
        var diameter = radius * 2f;

        using var bgPath = new GraphicsPath();
        bgPath.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        bgPath.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        bgPath.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        bgPath.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        bgPath.CloseFigure();

        using var bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            rect,
            System.Drawing.Color.FromArgb(255, 36, 34, 33),
            System.Drawing.Color.FromArgb(255, 19, 18, 18),
            LinearGradientMode.ForwardDiagonal);
        using var borderPen = new System.Drawing.Pen(
            System.Drawing.Color.FromArgb(200, 92, 87, 84),
            Math.Max(1f, size * 0.045f));
        graphics.FillPath(bgBrush, bgPath);
        graphics.DrawPath(borderPen, bgPath);

        var cx = size * 0.5f;
        var cy = size * 0.5f;
        var outer = size * 0.29f;
        var inner = size * 0.085f;
        var sparkPoints = new[]
        {
            new PointF(cx, cy - outer),
            new PointF(cx + inner, cy - inner),
            new PointF(cx + outer, cy),
            new PointF(cx + inner, cy + inner),
            new PointF(cx, cy + outer),
            new PointF(cx - inner, cy + inner),
            new PointF(cx - outer, cy),
            new PointF(cx - inner, cy - inner),
        };

        using var sparkBrush = new System.Drawing.SolidBrush(
            System.Drawing.Color.FromArgb(255, 243, 241, 240));
        graphics.FillPolygon(sparkBrush, sparkPoints);

        return bitmap;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr handle);
}
