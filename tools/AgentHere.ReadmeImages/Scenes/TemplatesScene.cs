using System.Windows;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>The launcher with the <c>/</c> template suggestions open.</summary>
internal static class TemplatesScene
{
    public static FrameworkElement Create(SceneText text, LauncherPreviewFactory launchers)
    {
        var launcher = launchers.Create(new LauncherPreviewState(
            SceneText.WorkspaceDirectory,
            SceneText.TemplatesSelectedPaths,
            Prompt: "/",
            TargetId: "codex",
            LaunchModeId: "interactive",
            ModelId: null,
            text.Templates));
        return SceneBackdrop.Wrap(launcher, new Thickness(28));
    }
}
