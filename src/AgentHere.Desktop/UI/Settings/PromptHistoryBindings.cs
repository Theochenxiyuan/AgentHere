using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.UI.Settings;

/// <summary>Everything the history page needs from the rest of the app, kept apart from the settings window.</summary>
internal sealed record PromptHistoryBindings(
    PromptHistoryStore Store,
    Func<IReadOnlyList<TargetProfile>> GetTargets,
    Func<TargetProfile, InvocationPayload, bool, Task<PromptLaunchResult>> Launch,
    Action<PromptHistoryEntry> EditInLauncher,
    Func<bool> HasUnsentLauncherText);
