using System.IO;
using System.Windows;

namespace AgentHere.ReadmeImages;

internal static class Program
{
    private static readonly string[] DesktopResourceDictionaries =
    [
        "pack://application:,,,/AgentHere.Desktop;component/Themes/OpenCodeDark.xaml",
        "pack://application:,,,/AgentHere.Desktop;component/Localization/Strings.zh-CN.xaml",
        "pack://application:,,,/AgentHere.Desktop;component/Themes/Controls.xaml",
    ];

    [STAThread]
    private static int Main(string[] args)
    {
        var outputDirectory = ParseOutputDirectory(args);
        if (outputDirectory is null)
        {
            Console.Error.WriteLine("Usage: AgentHere.ReadmeImages --out <directory> [--video | --static]");
            return 2;
        }

        var mode = args.Any(arg => string.Equals(arg, "--video", StringComparison.OrdinalIgnoreCase))
            ? ReadmeRenderMode.VideoOnly
            : args.Any(arg => string.Equals(arg, "--static", StringComparison.OrdinalIgnoreCase))
                ? ReadmeRenderMode.StaticOnly
                : ReadmeRenderMode.AllReadmeImages;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var source in DesktopResourceDictionaries)
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) });
        }

        app.Startup += async (_, _) =>
        {
            var exitCode = 0;
            try
            {
                var written = await ReadmeImageJob.RunAsync(outputDirectory, mode);
                foreach (var path in written)
                {
                    Console.WriteLine(path);
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                exitCode = 1;
            }
            finally
            {
                app.Shutdown(exitCode);
            }
        };

        return app.Run();
    }

    private static string? ParseOutputDirectory(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--out", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(args[i + 1]);
            }
        }

        return null;
    }
}
