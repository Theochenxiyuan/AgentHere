using System.IO;
using System.Windows.Media.Imaging;

namespace AgentHere.Desktop.UI.Launcher;

internal static class ImageThumbnailLoader
{
    public const int ToolTipPixelWidth = 320;

    /// <summary>Decodes an image file at tooltip size; null when the file is missing or not a readable image.</summary>
    public static BitmapImage? TryLoadFile(string path)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            var pixelWidth = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = Math.Min(pixelWidth, ToolTipPixelWidth);
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or FileFormatException)
        {
            return null;
        }
    }
}
