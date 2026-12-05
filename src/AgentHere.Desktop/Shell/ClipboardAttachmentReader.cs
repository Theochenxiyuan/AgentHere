using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHere.Desktop.Shell;

internal sealed record ClipboardImage(byte[] PngBytes, int PixelWidth, int PixelHeight, BitmapSource Thumbnail);

internal enum ClipboardAttachmentKind
{
    None,
    Files,
    Image,
    UnreadableImage,
}

internal readonly record struct ClipboardAttachment(
    ClipboardAttachmentKind Kind,
    IReadOnlyList<string>? Paths = null,
    ClipboardImage? Image = null);

/// <summary>
/// Reads non-text clipboard content (copied files, screenshots) for the launcher.
/// Text always wins so that pasting from apps that offer text plus a bitmap (Office, browsers) keeps working.
/// </summary>
internal static class ClipboardAttachmentReader
{
    private const string PngFormat = "PNG";
    private const int ThumbnailMaxPixelWidth = 320;

    public static ClipboardAttachment Read()
    {
        var data = TryGetDataObject();
        if (data is null ||
            data.GetDataPresent(System.Windows.DataFormats.UnicodeText) ||
            data.GetDataPresent(System.Windows.DataFormats.Text))
        {
            return new ClipboardAttachment(ClipboardAttachmentKind.None);
        }

        if (data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            if (data.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            {
                return new ClipboardAttachment(ClipboardAttachmentKind.Files, Paths: paths);
            }

            return new ClipboardAttachment(ClipboardAttachmentKind.None);
        }

        var hasPng = data.GetDataPresent(PngFormat);
        var hasBitmap = data.GetDataPresent(System.Windows.DataFormats.Bitmap);
        if (!hasPng && !hasBitmap)
        {
            return new ClipboardAttachment(ClipboardAttachmentKind.None);
        }

        var image = (hasPng ? TryReadPng(data) : null) ?? (hasBitmap ? TryReadBitmap() : null);
        return image is null
            ? new ClipboardAttachment(ClipboardAttachmentKind.UnreadableImage)
            : new ClipboardAttachment(ClipboardAttachmentKind.Image, Image: image);
    }

    private static System.Windows.IDataObject? TryGetDataObject()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                return System.Windows.Clipboard.GetDataObject();
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(20);
            }
            catch (ExternalException)
            {
                return null;
            }
        }

        return null;
    }

    private static ClipboardImage? TryReadPng(System.Windows.IDataObject data)
    {
        try
        {
            if (data.GetData(PngFormat) is not Stream stream)
            {
                return null;
            }

            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.ToArray();
            if (bytes.Length == 0)
            {
                return null;
            }

            using var decodeStream = new MemoryStream(bytes, writable: false);
            var decoder = BitmapDecoder.Create(decodeStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            return new ClipboardImage(bytes, frame.PixelWidth, frame.PixelHeight, CreateThumbnail(bytes, frame.PixelWidth));
        }
        catch (Exception exception) when (exception is ExternalException or IOException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static ClipboardImage? TryReadBitmap()
    {
        try
        {
            var source = System.Windows.Clipboard.GetImage();
            if (source is null || source.PixelWidth <= 0 || source.PixelHeight <= 0)
            {
                return null;
            }

            // Screenshot DIBs often carry a 32-bit format with an all-zero alpha channel; dropping alpha keeps them visible.
            var opaque = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(opaque));
            using var buffer = new MemoryStream();
            encoder.Save(buffer);
            var bytes = buffer.ToArray();
            return new ClipboardImage(bytes, source.PixelWidth, source.PixelHeight, CreateThumbnail(bytes, source.PixelWidth));
        }
        catch (Exception exception) when (exception is ExternalException or IOException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static BitmapSource CreateThumbnail(byte[] pngBytes, int pixelWidth)
    {
        var thumbnail = new BitmapImage();
        thumbnail.BeginInit();
        thumbnail.CacheOption = BitmapCacheOption.OnLoad;
        thumbnail.StreamSource = new MemoryStream(pngBytes, writable: false);
        thumbnail.DecodePixelWidth = Math.Min(pixelWidth, ThumbnailMaxPixelWidth);
        thumbnail.EndInit();
        thumbnail.Freeze();
        return thumbnail;
    }
}
