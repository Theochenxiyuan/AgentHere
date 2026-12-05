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

    // 1080 DIP wide scene rendered to a 1920 px wide video.
    private const double VideoRenderScale = 1920d / 1080d;

    /// <param name="videoOnly">Render only the shareable <c>hero-*.mp4</c> videos instead of the README images.</param>
    public static async Task<IReadOnlyList<string>> RunAsync(string outputDirectory, bool videoOnly)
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

                var heroScene = HeroAnimationScene.Create(text, launchers);
                if (videoOnly)
                {
                    var videoPath = Path.Combine(outputDirectory, $"hero-{text.FileSuffix}.mp4");
                    await AnimationEncoder.SaveAsync(
                        heroScene.Root,
                        HeroAnimationScene.TotalFrames,
                        HeroAnimationScene.Fps,
                        VideoRenderScale,
                        heroScene.SetFrame,
                        videoPath,
                        AnimationFormat.Mp4,
                        SceneBackdrop.CreateBaseBrush());
                    written.Add(videoPath);
                    continue;
                }

                var heroPath = Path.Combine(outputDirectory, $"hero-{text.FileSuffix}.webp");
                await AnimationEncoder.SaveAsync(
                    heroScene.Root,
                    HeroAnimationScene.TotalFrames,
                    HeroAnimationScene.Fps,
                    AnimatedRenderScale,
                    heroScene.SetFrame,
                    heroPath,
                    AnimationFormat.Webp);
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
