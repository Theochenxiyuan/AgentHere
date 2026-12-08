namespace AgentHere.Core.Diagnostics;

public enum EnvironmentItemState
{
    ReadyEnabled = 0,
    ReadyDisabled = 1,
    NotDetected = 2,
    Warning = 3,
    Error = 4,
}

public enum HotkeyHealthKind
{
    Disabled = 0,
    Registered = 1,
    Conflict = 2,
    InvalidGesture = 3,
    Failed = 4,
}

public enum CliAliasHealthKind
{
    SparsePackageAlias = 0,
    ClassicCmdWrapper = 1,
    Unavailable = 2,
}

public sealed record AgentHealthItem(
    string Id,
    string DisplayName,
    bool IsDesktopApp,
    bool IsCustom,
    bool Enabled,
    bool IsDetected,
    string? LocatedPath,
    string? ProtocolScheme,
    string EffectiveExecutable,
    bool HasExecutableOverride,
    bool IsPrefillOnly = false)
{
    public EnvironmentItemState State => IsDetected
        ? Enabled ? EnvironmentItemState.ReadyEnabled : EnvironmentItemState.ReadyDisabled
        : EnvironmentItemState.NotDetected;

    public bool IsNewlyDiscovered => !IsCustom && IsDetected && !Enabled;
}

public sealed record TerminalHealthItem(
    string Id,
    string DisplayName,
    string HostMode,
    bool IsSelected,
    bool IsDetected,
    string? LocatedPath,
    bool HasOverride)
{
    public EnvironmentItemState State => IsDetected
        ? IsSelected ? EnvironmentItemState.ReadyEnabled : EnvironmentItemState.ReadyDisabled
        : EnvironmentItemState.NotDetected;
}

public sealed record ExplorerHealthSummary(
    bool IsRegistered,
    bool NeedsRepair,
    bool CanRepair,
    string ActiveModeName,
    string? RegisteredPath)
{
    public EnvironmentItemState State => IsRegistered && !NeedsRepair
        ? EnvironmentItemState.ReadyEnabled
        : NeedsRepair
            ? EnvironmentItemState.Warning
            : CanRepair
                ? EnvironmentItemState.ReadyDisabled
                : EnvironmentItemState.NotDetected;
}

public sealed record HotkeyHealthSummary(
    bool IsEnabled,
    string Gesture,
    HotkeyHealthKind Kind)
{
    public EnvironmentItemState State => Kind switch
    {
        HotkeyHealthKind.Registered => EnvironmentItemState.ReadyEnabled,
        HotkeyHealthKind.Disabled => EnvironmentItemState.ReadyDisabled,
        HotkeyHealthKind.Conflict => EnvironmentItemState.Warning,
        _ => EnvironmentItemState.Error,
    };
}

public sealed record CliAliasHealthSummary(
    CliAliasHealthKind Kind,
    string? LocatedPath)
{
    public bool IsReady => Kind != CliAliasHealthKind.Unavailable;

    public EnvironmentItemState State => IsReady
        ? EnvironmentItemState.ReadyEnabled
        : EnvironmentItemState.NotDetected;
}

public sealed record EnvironmentHealthReport(
    DateTimeOffset ScannedAt,
    IReadOnlyList<AgentHealthItem> Agents,
    IReadOnlyList<TerminalHealthItem> Terminals,
    string ActiveTerminalHostMode,
    string ActiveTerminalId,
    ExplorerHealthSummary Explorer,
    HotkeyHealthSummary Hotkey,
    CliAliasHealthSummary CliAlias)
{
    public int DetectedAgentsCount => Agents.Count(a => a.IsDetected);

    public int DetectedDesktopAgentsCount => Agents.Count(a => a.IsDesktopApp && a.IsDetected);

    public int DetectedCliAgentsCount => Agents.Count(a => !a.IsDesktopApp && a.IsDetected);

    public int DesktopAgentsCount => Agents.Count(a => a.IsDesktopApp);

    public int CliAgentsCount => Agents.Count(a => !a.IsDesktopApp);

    public int EnabledDetectedAgentsCount => Agents.Count(a => a.IsDetected && a.Enabled);

    public IReadOnlyList<AgentHealthItem> NewlyDiscoveredAgents =>
        Agents.Where(a => a.IsNewlyDiscovered).ToArray();

    public bool HasAnyDetectedAgent => DetectedAgentsCount > 0;

    public TerminalHealthItem? ActiveTerminal =>
        Terminals.FirstOrDefault(t =>
            string.Equals(t.HostMode, ActiveTerminalHostMode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Id, ActiveTerminalId, StringComparison.OrdinalIgnoreCase));

    public bool IsActiveTerminalReady => ActiveTerminal?.IsDetected == true;

    public TerminalHealthItem? RecommendedTerminal =>
        EnvironmentHealthPlanner.RecommendTerminal(Terminals, ActiveTerminalHostMode, ActiveTerminalId);

    public AgentHealthItem? RecommendedFirstAgent =>
        EnvironmentHealthPlanner.RecommendFirstAgent(Agents);
}

public static class EnvironmentHealthPlanner
{
    private static readonly string[] ClassicTerminalPriority =
    [
        "wt",
        "wezterm",
        "alacritty",
        "tabby",
        "conhost",
    ];

    public static TerminalHealthItem? RecommendTerminal(
        IReadOnlyList<TerminalHealthItem> terminals,
        string activeHostMode,
        string activeTerminalId)
    {
        ArgumentNullException.ThrowIfNull(terminals);

        var active = terminals.FirstOrDefault(t =>
            string.Equals(t.HostMode, activeHostMode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(t.Id, activeTerminalId, StringComparison.OrdinalIgnoreCase));
        if (active is { IsDetected: true })
        {
            return active;
        }

        foreach (var preferredId in ClassicTerminalPriority)
        {
            var match = terminals.FirstOrDefault(t =>
                string.Equals(t.HostMode, "classic", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(t.Id, preferredId, StringComparison.OrdinalIgnoreCase) &&
                t.IsDetected);
            if (match is not null)
            {
                return match;
            }
        }

        return terminals.FirstOrDefault(t => t.IsDetected);
    }

    public static AgentHealthItem? RecommendFirstAgent(IReadOnlyList<AgentHealthItem> agents)
    {
        ArgumentNullException.ThrowIfNull(agents);

        return agents.FirstOrDefault(a => a.Enabled && a.IsDetected)
            ?? agents.FirstOrDefault(a => a.IsDetected);
    }

    public static bool ShouldShowOnboardingOnStartup(
        bool? savedOnboardingCompleted,
        bool hasExistingSettingsBeforeInit,
        bool startInBackground,
        bool welcomeRequested,
        bool hasInitialActivation,
        bool hasInitialSettingsTab,
        bool isAfterUpdate)
    {
        if (savedOnboardingCompleted == true)
        {
            return false;
        }

        if (hasInitialActivation || hasInitialSettingsTab || isAfterUpdate)
        {
            return false;
        }

        // Legacy users who already have settings.json and no onboarding state file should not be interrupted.
        if (savedOnboardingCompleted is null && hasExistingSettingsBeforeInit)
        {
            return false;
        }

        if (welcomeRequested)
        {
            return true;
        }

        if (startInBackground)
        {
            return false;
        }

        return true;
    }
}
