using System.Windows;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private const double PromptMinMaxHeight = 180;
    private const double PromptMaxHeightWorkAreaRatio = 0.45;

    private void InitializeSizing() => SizeChanged += OnLauncherSizeChanged;

    /// <summary>Caps the prompt box at a share of the hosting monitor's work area, in unscaled card units.</summary>
    private void UpdatePromptMaxHeight()
    {
        var workHeight = WindowPlacementHelper.GetMonitorWorkAreaHeightDips(this);
        var maxHeight = workHeight * PromptMaxHeightWorkAreaRatio / _uiScale;
        PromptTextBox.MaxHeight = Math.Max(PromptMinMaxHeight, Math.Floor(maxHeight));
        UpdateInlineOutputMaxHeight(workHeight);
    }

    private void OnLauncherSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible && e.HeightChanged && e.NewSize.Height > e.PreviousSize.Height)
        {
            WindowPlacementHelper.KeepWindowBottomInWorkArea(this, e.NewSize.Height);
        }

        RepositionClipboardImagePopup();
    }
}
