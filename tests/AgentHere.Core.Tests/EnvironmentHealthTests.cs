using AgentHere.Core.Diagnostics;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class EnvironmentHealthTests
{
    [Fact]
    public void RecommendTerminal_PrefersActiveTerminalWhenDetected()
    {
        TerminalHealthItem[] terminals =
        [
            new("wt", "Windows Terminal", "classic", IsSelected: false, IsDetected: true, @"C:\wt.exe", false),
            new("wezterm", "WezTerm", "classic", IsSelected: true, IsDetected: true, @"C:\wezterm.exe", false),
            new("conhost", "Windows Console", "classic", IsSelected: false, IsDetected: true, @"C:\conhost.exe", false),
        ];

        var recommended = EnvironmentHealthPlanner.RecommendTerminal(terminals, "classic", "wezterm");

        Assert.NotNull(recommended);
        Assert.Equal("wezterm", recommended!.Id);
    }

    [Fact]
    public void RecommendTerminal_FallsBackByPriorityWhenActiveIsMissing()
    {
        TerminalHealthItem[] terminals =
        [
            new("wt", "Windows Terminal", "classic", IsSelected: true, IsDetected: false, null, false),
            new("alacritty", "Alacritty", "classic", IsSelected: false, IsDetected: true, @"C:\alacritty.exe", false),
            new("conhost", "Windows Console", "classic", IsSelected: false, IsDetected: true, @"C:\conhost.exe", false),
        ];

        var recommended = EnvironmentHealthPlanner.RecommendTerminal(terminals, "classic", "wt");

        Assert.NotNull(recommended);
        Assert.Equal("alacritty", recommended!.Id);
    }

    [Fact]
    public void RecommendTerminal_FallsBackToAgentEnvironmentWhenNoClassicDetected()
    {
        TerminalHealthItem[] terminals =
        [
            new("wt", "Windows Terminal", "classic", IsSelected: true, IsDetected: false, null, false),
            new("herdr", "Herdr", "agent-env", IsSelected: false, IsDetected: true, @"C:\herdr-app.exe", false),
        ];

        var recommended = EnvironmentHealthPlanner.RecommendTerminal(terminals, "classic", "wt");

        Assert.NotNull(recommended);
        Assert.Equal("herdr", recommended!.Id);
    }

    [Fact]
    public void RecommendFirstAgent_PrefersEnabledDetectedThenDetected()
    {
        AgentHealthItem[] agents =
        [
            new("pi", "Pi", false, false, Enabled: true, IsDetected: false, null, null, "pi", false),
            new("codex", "Codex CLI", false, false, Enabled: false, IsDetected: true, @"C:\codex.cmd", null, "codex", false),
            new("claude", "Claude Code", false, false, Enabled: true, IsDetected: true, @"C:\claude.exe", null, "claude", false),
        ];

        var first = EnvironmentHealthPlanner.RecommendFirstAgent(agents);
        Assert.NotNull(first);
        Assert.Equal("claude", first!.Id);

        AgentHealthItem[] disabledOnly =
        [
            new("pi", "Pi", false, false, Enabled: true, IsDetected: false, null, null, "pi", false),
            new("codex", "Codex CLI", false, false, Enabled: false, IsDetected: true, @"C:\codex.cmd", null, "codex", false),
        ];

        var fallback = EnvironmentHealthPlanner.RecommendFirstAgent(disabledOnly);
        Assert.NotNull(fallback);
        Assert.Equal("codex", fallback!.Id);
    }

    [Fact]
    public void Report_IdentifiesNewlyDiscoveredBuiltInAgentsOnly()
    {
        AgentHealthItem[] agents =
        [
            new("pi", "Pi", false, false, Enabled: true, IsDetected: true, @"C:\pi.cmd", null, "pi", false),
            new("codex", "Codex CLI", false, false, Enabled: false, IsDetected: true, @"C:\codex.cmd", null, "codex", false),
            new("claude", "Claude Code", false, false, Enabled: false, IsDetected: false, null, null, "claude", false),
            new("opencode-desktop", "OpenCode Desktop", IsDesktopApp: true, IsCustom: false, Enabled: false, IsDetected: true, @"C:\OpenCode.exe", "opencode", "OpenCode.exe", false),
            new("custom1", "Custom", false, IsCustom: true, Enabled: false, IsDetected: true, @"C:\custom.exe", null, "custom", false),
        ];

        var report = new EnvironmentHealthReport(
            ScannedAt: DateTimeOffset.UtcNow,
            Agents: agents,
            Terminals: [],
            ActiveTerminalHostMode: "classic",
            ActiveTerminalId: "wt",
            Explorer: new ExplorerHealthSummary(true, false, true, "SparsePackage", @"C:\app"),
            Hotkey: new HotkeyHealthSummary(false, "Alt+Space", HotkeyHealthKind.Disabled),
            CliAlias: new CliAliasHealthSummary(CliAliasHealthKind.SparsePackageAlias, null));

        Assert.Equal(4, report.DetectedAgentsCount);
        Assert.Equal(1, report.DetectedDesktopAgentsCount);
        Assert.Equal(3, report.DetectedCliAgentsCount);
        Assert.Equal(1, report.DesktopAgentsCount);
        Assert.Equal(4, report.CliAgentsCount);
        Assert.Equal(1, report.EnabledDetectedAgentsCount);
        Assert.Collection(
            report.NewlyDiscoveredAgents,
            first => Assert.Equal("codex", first.Id),
            second => Assert.Equal("opencode-desktop", second.Id));
    }

    [Theory]
    // Completed onboarding never opens automatically
    [InlineData(true, false, false, true, false, false, false, false)]
    // Legacy user (no onboarding file, existing settings.json) is not interrupted
    [InlineData(null, true, false, false, false, false, false, false)]
    [InlineData(null, true, false, true, false, false, false, false)]
    // Fresh install with --welcome opens onboarding
    [InlineData(null, false, false, true, false, false, false, true)]
    // Fresh install where installer pre-wrote onboarding-state=false (e.g., autostart task created settings.json)
    [InlineData(false, true, false, true, false, false, false, true)]
    // Fresh install direct launch opens onboarding
    [InlineData(null, false, false, false, false, false, false, true)]
    // Background launch without --welcome stays silent
    [InlineData(null, false, true, false, false, false, false, false)]
    [InlineData(false, true, true, false, false, false, false, false)]
    // Explorer activation, explicit settings tab, or after-update never opens onboarding
    [InlineData(false, false, false, true, true, false, false, false)]
    [InlineData(false, false, false, true, false, true, false, false)]
    [InlineData(false, false, false, true, false, false, true, false)]
    public void ShouldShowOnboardingOnStartup_FollowsFreshInstallAndNonIntrusiveRules(
        bool? savedCompleted,
        bool hasExistingSettings,
        bool startInBackground,
        bool welcomeRequested,
        bool hasInitialActivation,
        bool hasInitialSettingsTab,
        bool isAfterUpdate,
        bool expected)
    {
        var actual = EnvironmentHealthPlanner.ShouldShowOnboardingOnStartup(
            savedOnboardingCompleted: savedCompleted,
            hasExistingSettingsBeforeInit: hasExistingSettings,
            startInBackground: startInBackground,
            welcomeRequested: welcomeRequested,
            hasInitialActivation: hasInitialActivation,
            hasInitialSettingsTab: hasInitialSettingsTab,
            isAfterUpdate: isAfterUpdate);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(true, false, true, EnvironmentItemState.ReadyEnabled)]
    [InlineData(false, true, true, EnvironmentItemState.Warning)]
    [InlineData(false, false, true, EnvironmentItemState.ReadyDisabled)]
    [InlineData(false, false, false, EnvironmentItemState.NotDetected)]
    public void ExplorerHealthSummary_State_DistinguishesReadyMismatchNotRegisteredAndMissingFiles(
        bool isRegistered,
        bool needsRepair,
        bool canRepair,
        EnvironmentItemState expected)
    {
        var summary = new ExplorerHealthSummary(
            IsRegistered: isRegistered,
            NeedsRepair: needsRepair,
            CanRepair: canRepair,
            ActiveModeName: "modern",
            RegisteredPath: isRegistered ? @"C:\Program Files\AgentHere" : null);

        Assert.Equal(expected, summary.State);
    }
}
