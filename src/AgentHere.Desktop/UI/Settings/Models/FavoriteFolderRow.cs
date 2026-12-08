using System.Windows;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed record FavoriteFolderRow(
    string DisplayName,
    string FullPath,
    bool IsScratch,
    bool IsDefault,
    bool Exists,
    bool CanMoveUp,
    bool CanMoveDown)
{
    public Visibility DefaultBadgeVisibility => IsDefault ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MissingBadgeVisibility => Exists ? Visibility.Collapsed : Visibility.Visible;

    public Visibility SetDefaultVisibility => IsDefault || !Exists ? Visibility.Collapsed : Visibility.Visible;

    public Visibility OpenVisibility => IsScratch ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EditVisibility => IsScratch ? Visibility.Collapsed : Visibility.Visible;
}
