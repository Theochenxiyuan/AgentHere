using System.Windows;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed record HistoryListItem(
    string Id,
    string FirstLine,
    string DirectoryName,
    string TargetSummary,
    string RelativeTime,
    Visibility FailedVisibility);
