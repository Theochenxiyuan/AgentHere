using System.Windows;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed record TargetOptionItem(
    string Id,
    string DisplayName,
    string ExecutableHint,
    bool IsSelected,
    Visibility CheckVisibility);
