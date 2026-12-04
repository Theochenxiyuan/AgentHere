using System.Windows;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed record FolderOptionItem(
    string DisplayName,
    string FullPath,
    Visibility DefaultBadgeVisibility,
    bool IsSelected,
    Visibility CheckVisibility);
