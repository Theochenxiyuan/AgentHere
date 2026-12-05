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
    private const double RenderScale = 2d;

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

                written.Add(Save(HeroScene.Create(text, launchers), outputDirectory, $"hero-{text.FileSuffix}.png"));
                written.Add(Save(TemplatesScene.Create(text, launchers), outputDirectory, $"templates-{text.FileSuffix}.png"));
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

    private static string Save(System.Windows.FrameworkElement scene, string outputDirectory, string fileName)
    {
        var path = Path.Combine(outputDirectory, fileName);
        PngRenderer.Save(scene, path, RenderScale);
        return path;
    }
}
