using System.Windows;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed record ModelOptionItem(
    string Id,
    string DisplayName,
    string ProviderHint,
    string ToolTipText,
    bool IsSelected,
    Visibility CheckVisibility);
