using AgentHere.Desktop.Shell.Updates;

namespace AgentHere.Desktop.UI.Settings;

/// <summary>Update state shared with the tray menu, plus what the settings page needs before installing.</summary>
internal sealed record UpdateBindings(
    UpdateCoordinator Coordinator,
    Func<bool> HasUnsentLauncherText);
