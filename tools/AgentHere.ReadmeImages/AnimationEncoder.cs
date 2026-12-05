using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHere.ReadmeImages;

internal enum AnimationFormat
{
    /// <summary>Looping Animated WebP with transparency, for the README.</summary>
    Webp,

    /// <summary>H.264 MP4 for sharing outside GitHub; transparent areas are filled with a matte.</summary>
    Mp4,
}

/// <summary>Streams rendered WPF frames directly into ffmpeg to produce an animation file.</summary>
internal static class AnimationEncoder
{
    public static async Task SaveAsync(
        FrameworkElement scene,
        int frameCount,
        int fps,
        double scale,
        Action<int> prepareFrame,
        string outputPath,
        AnimationFormat format,
        Brush? matte = null)
    {
        PngRenderer.Layout(scene);

        var pixelWidth = (int)Math.Ceiling(scene.ActualWidth * scale);
        var pixelHeight = (int)Math.Ceiling(scene.ActualHeight * scale);
        if (format == AnimationFormat.Mp4)
        {
            // yuv420p needs even dimensions.
            pixelWidth += pixelWidth % 2;
            pixelHeight += pixelHeight % 2;
        }

        var stride = pixelWidth * 4;
        var buffer = new byte[stride * pixelHeight];
        var renderTarget = new RenderTargetBitmap(pixelWidth, pixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var matteVisual = matte is null ? null : CreateMatte(matte, pixelWidth / scale, pixelHeight / scale);

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in BuildArguments(pixelWidth, pixelHeight, fps, format, outputPath))
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start ffmpeg.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                "ffmpeg was not found on PATH. Install ffmpeg (with libwebp_anim and libx264 support) to generate README animations.",
                ex);
        }

        using (process)
        {
            var stderrTask = process.StandardError.ReadToEndAsync();
            try
            {
                await using var stdin = process.StandardInput.BaseStream;
                for (var frame = 0; frame < frameCount; frame++)
                {
                    prepareFrame(frame);
                    scene.UpdateLayout();

                    renderTarget.Clear();
                    if (matteVisual is not null)
                    {
                        renderTarget.Render(matteVisual);
                    }

                    renderTarget.Render(scene);

                    var unpremultiplied = new FormatConvertedBitmap(renderTarget, PixelFormats.Bgra32, null, 0);
                    unpremultiplied.CopyPixels(buffer, stride, 0);
                    await stdin.WriteAsync(buffer);
                }

                await stdin.FlushAsync();
            }
            catch (IOException)
            {
                // Let ffmpeg's exit code and stderr report the root cause below.
            }

            await process.WaitForExitAsync();
            var stderr = await stderrTask;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"ffmpeg exited with code {process.ExitCode}:{Environment.NewLine}{stderr}");
            }
        }
    }

    private static List<string> BuildArguments(int width, int height, int fps, AnimationFormat format, string outputPath)
    {
        List<string> arguments =
        [
            "-y",
            "-f", "rawvideo",
            "-pix_fmt", "bgra",
            "-s", $"{width}x{height}",
            "-r", fps.ToString(),
            "-i", "pipe:0",
        ];

        arguments.AddRange(format switch
        {
            AnimationFormat.Webp =>
            [
                "-c:v", "libwebp_anim",
                "-lossless", "0",
                "-quality", "88",
                "-compression_level", "6",
                "-loop", "0",
            ],
            AnimationFormat.Mp4 =>
            [
                "-c:v", "libx264",
                "-preset", "slow",
                "-crf", "16",
                "-tune", "animation",
                "-vf", "scale=out_color_matrix=bt709:out_range=tv",
                "-pix_fmt", "yuv420p",
                "-colorspace", "bt709",
                "-color_primaries", "bt709",
                "-color_trc", "bt709",
                "-movflags", "+faststart",
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        });

        arguments.Add("-an");
        arguments.Add(outputPath);
        return arguments;
    }

    private static DrawingVisual CreateMatte(Brush brush, double width, double height)
    {
        var visual = new DrawingVisual();
        using var context = visual.RenderOpen();
        context.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        return visual;
    }
}
