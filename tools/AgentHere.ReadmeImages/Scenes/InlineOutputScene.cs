using System.Windows;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>The launcher displaying rendered inline Markdown output for a one-shot Print run.</summary>
internal static class InlineOutputScene
{
    public static FrameworkElement Create(SceneText text, LauncherPreviewFactory launchers)
    {
        var launcher = launchers.CreateInlineOutput(new InlineOutputPreviewState(
            SceneText.WorkspaceDirectory,
            SceneText.InlineOutputSelectedPaths,
            Prompt: text.InlineOutputPrompt,
            TargetId: "pi",
            LaunchModeId: "print",
            ModelId: LauncherPreviewFactory.HeroModelId,
            MarkdownOutput: text.InlineOutputMarkdown,
            Elapsed: TimeSpan.FromSeconds(2.4),
            text.Templates));
        return SceneBackdrop.Wrap(launcher, new Thickness(28));
    }
}
