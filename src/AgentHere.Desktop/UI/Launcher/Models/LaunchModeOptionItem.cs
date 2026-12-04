using System.Windows;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed record LaunchModeOptionItem(
    string Id,
    string Label,
    string Description,
    bool IsSelected,
    Visibility CheckVisibility);
