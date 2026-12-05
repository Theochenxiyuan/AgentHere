using System.Windows;
using System.Windows.Controls;
using AgentHere.Desktop.Shell;

namespace AgentHere.ReadmeImages.Scenes;

/// <summary>Explorer with the context menu open on the left, and the launcher it opens on the right.</summary>
internal static class HeroScene
{
    private const double SceneWidth = 1460;
    private const double MinSceneHeight = 698;
    private const double ExplorerLeft = 48;
    private const double ExplorerTop = 50;
    private const double SceneEdge = 48;
    private const double LauncherShadowMargin = 18;

    public static FrameworkElement Create(SceneText text, LauncherPreviewFactory launchers)
    {
        var canvas = new Canvas { Width = SceneWidth, Height = MinSceneHeight };
        var root = SceneBackdrop.Wrap(canvas, new Thickness(0));

        var explorer = new ExplorerMock(text);
        Place(canvas, explorer, ExplorerLeft, ExplorerTop);
        PngRenderer.Layout(root);

        var row = explorer.GetRow(text.RightClickedRowIndex);
        var rowTop = row.TranslatePoint(new Point(0, 0), canvas);
        var click = new Point(rowTop.X + 124, rowTop.Y + (row.ActualHeight / 2));
        var menu = new ContextMenuMock(text, AppIconFactory.CreateWpfIcon(64), opensUpward: false);
        PngRenderer.Layout(menu);
        Place(canvas, menu, click.X, click.Y);
        canvas.Height = Math.Max(MinSceneHeight, click.Y + menu.DesiredSize.Height + SceneEdge);
        PngRenderer.Layout(root);

        var item = menu.HighlightedItem;
        var itemTop = item.TranslatePoint(new Point(0, 0), canvas);
        var itemCenterY = itemTop.Y + (item.ActualHeight / 2);

        var launcher = launchers.Create(new LauncherPreviewState(
            SceneText.WorkspaceDirectory,
            SceneText.HeroSelectedPaths,
            text.HeroPrompt,
            TargetId: "claude",
            LaunchModeId: "interactive",
            ModelId: "sonnet",
            text.Templates));
        PngRenderer.Layout(launcher);
        var launcherLeft = SceneWidth - SceneEdge - launcher.DesiredSize.Width + LauncherShadowMargin;
        var launcherTop = Math.Min(
            itemCenterY - 46,
            canvas.Height - SceneEdge - launcher.DesiredSize.Height + LauncherShadowMargin);
        Place(canvas, launcher, launcherLeft, launcherTop);

        var cursor = MockIcons.MouseCursor();
        Place(canvas, cursor, itemTop.X + 168, itemCenterY - 3);

        PngRenderer.Layout(root);
        return root;
    }

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }
}
