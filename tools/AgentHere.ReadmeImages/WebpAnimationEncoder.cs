using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentHere.ReadmeImages;

/// <summary>Streams rendered WPF frames directly into ffmpeg to produce a looping Animated WebP.</summary>
internal static class WebpAnimationEncoder
{
    public static async Task SaveAsync(
        FrameworkElement scene,
        int frameCount,
        int fps,
        double scale,
        Action<int> prepareFrame,
        string outputPath,
        int quality = 88)
    {
        PngRenderer.Layout(scene);

        var pixelWidth = (int)Math.Ceiling(scene.ActualWidth * scale);
        var pixelHeight = (int)Math.Ceiling(scene.ActualHeight * scale);
        var stride = pixelWidth * 4;
        var buffer = new byte[stride * pixelHeight];
        var renderTarget = new RenderTargetBitmap(pixelWidth, pixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("rawvideo");
        startInfo.ArgumentList.Add("-pix_fmt");
        startInfo.ArgumentList.Add("bgra");
        startInfo.ArgumentList.Add("-s");
        startInfo.ArgumentList.Add($"{pixelWidth}x{pixelHeight}");
        startInfo.ArgumentList.Add("-r");
        startInfo.ArgumentList.Add(fps.ToString());
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add("pipe:0");
        startInfo.ArgumentList.Add("-c:v");
        startInfo.ArgumentList.Add("libwebp_anim");
        startInfo.ArgumentList.Add("-lossless");
        startInfo.ArgumentList.Add("0");
        startInfo.ArgumentList.Add("-quality");
        startInfo.ArgumentList.Add(quality.ToString());
        startInfo.ArgumentList.Add("-compression_level");
        startInfo.ArgumentList.Add("6");
        startInfo.ArgumentList.Add("-loop");
        startInfo.ArgumentList.Add("0");
        startInfo.ArgumentList.Add("-an");
        startInfo.ArgumentList.Add(outputPath);

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start ffmpeg.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                "ffmpeg was not found on PATH. Install ffmpeg (with libwebp_anim support) to generate animated README hero images.",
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
}
