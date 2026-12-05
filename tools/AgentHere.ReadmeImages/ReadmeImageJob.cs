using System.IO;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI;
using AgentHere.ReadmeImages.Scenes;

namespace AgentHere.ReadmeImages;

internal static class ReadmeImageJob
{
    private const double StaticRenderScale = 2d;
    private const double AnimatedRenderScale = 1.25d;

    public static async Task<IReadOnlyList<string>> RunAsync(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);

        using var theme = new ThemeManager();
        theme.ApplyMode(AppThemeModes.Dark);
        var languages = new LanguageManager();

        // A throwaway history file keeps the user's real prompt history out of the images.
        var scratchDirectory = Path.Combine(Path.GetTempPath(), "AgentHere.ReadmeImages", Guid.NewGuid().ToString("N"));
        var history = new PromptHistoryStore(Path.Combine(scratchDirectory, "prompt-history.json"));
        var launchers = new LauncherPreviewFactory(theme, languages, history);

        var written = new List<string>();
        try
        {
            foreach (var text in SceneText.All)
            {
                languages.ApplyMode(text.Language);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                var heroPath = Path.Combine(outputDirectory, $"hero-{text.FileSuffix}.webp");
                var heroScene = HeroAnimationScene.Create(text, launchers);
                await WebpAnimationEncoder.SaveAsync(
                    heroScene.Root,
                    HeroAnimationScene.TotalFrames,
                    HeroAnimationScene.Fps,
                    AnimatedRenderScale,
                    heroScene.SetFrame,
                    heroPath);
                written.Add(heroPath);

                written.Add(SavePng(TemplatesScene.Create(text, launchers), outputDirectory, $"templates-{text.FileSuffix}.png"));
            }
        }
        finally
        {
            launchers.CloseAll();
            if (Directory.Exists(scratchDirectory))
            {
                Directory.Delete(scratchDirectory, recursive: true);
            }
        }

        return written;
    }

    private static string SavePng(System.Windows.FrameworkElement scene, string outputDirectory, string fileName)
    {
        var path = Path.Combine(outputDirectory, fileName);
        PngRenderer.Save(scene, path, StaticRenderScale);
        return path;
    }
}
