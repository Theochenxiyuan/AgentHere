using AgentHere.Core.History;

namespace AgentHere.Desktop.UI.Launcher.Models;

internal sealed record RecentPromptItem(
    string Id,
    string FirstLine,
    string DirectoryName,
    string RelativeTime,
    string ToolTipText,
    PromptLaunchResult LastResult);
