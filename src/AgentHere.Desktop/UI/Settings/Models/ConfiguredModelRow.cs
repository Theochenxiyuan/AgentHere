namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed record ConfiguredModelRow(
    string Id,
    string DisplayName,
    string IdHint,
    bool CanMoveUp,
    bool CanMoveDown);
