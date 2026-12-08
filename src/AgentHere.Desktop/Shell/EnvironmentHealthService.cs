using System.IO;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Core.Diagnostics;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Shell;

internal sealed class EnvironmentHealthService
{
    private readonly TargetProber _targetProber;
    private readonly TerminalHostProber _terminalHostProber;
    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly Func<HotkeyRegistrationResult> _getHotkeyStatus;

    public EnvironmentHealthService(
        TargetProber targetProber,
        TerminalHostProber terminalHostProber,
        WindowsCommandShimResolver shimResolver,
        Func<HotkeyRegistrationResult> getHotkeyStatus)
    {
        _targetProber = targetProber;
        _terminalHostProber = terminalHostProber;
        _shimResolver = shimResolver;
        _getHotkeyStatus = getHotkeyStatus;
    }

    public async Task<EnvironmentHealthReport> ScanAsync(
        LauncherConfigSnapshot snapshot,
        bool refreshEnvironment = true,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // Read UI-bound state on the caller thread before launching background probes.
        var hotkeyStatus = _getHotkeyStatus();
        var conhostLabel = Loc.Get("Str_Health_Terminal_Conhost");

        return await Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            if (refreshEnvironment)
            {
                _targetProber.RefreshEnvironment();
            }

            var agentsTask = Task.Run(() => ProbeAgents(snapshot, ct), ct);
            var terminalsTask = Task.Run(() => ProbeTerminals(snapshot.Settings, conhostLabel, ct), ct);
            var explorerTask = Task.Run(ExplorerIntegrationService.Inspect, ct);

            Task.WaitAll([agentsTask, terminalsTask, explorerTask], ct);

            var explorerStatus = explorerTask.Result;
            var cliAlias = InspectCliAlias(explorerStatus, _shimResolver);

            var activeHostMode = TerminalHostModes.Normalize(snapshot.Settings.TerminalHostMode);
            var activeTerminalId = string.Equals(activeHostMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase)
                ? AgentTerminalEnvironments.Normalize(snapshot.Settings.AgentTerminalEnvironment)
                : ClassicTerminalTypes.Normalize(snapshot.Settings.ClassicTerminalType);

            var explorerSummary = new ExplorerHealthSummary(
                IsRegistered: explorerStatus.State == ExplorerIntegrationState.Registered,
                NeedsRepair: explorerStatus.State is ExplorerIntegrationState.PathMismatch or ExplorerIntegrationState.NotRegistered,
                CanRepair: explorerStatus.CanRepair,
                ActiveModeName: explorerStatus.ActiveMode == ExplorerIntegrationMode.ClassicRegistry ? "classic" : "modern",
                RegisteredPath: explorerStatus.RegisteredPath);

            var hotkeySummary = new HotkeyHealthSummary(
                IsEnabled: hotkeyStatus.IsEnabled,
                Gesture: GlobalHotkeySpec.FormatDisplay(hotkeyStatus.Gesture ?? snapshot.Settings.GlobalHotkeyGesture),
                Kind: MapHotkeyKind(hotkeyStatus.Status));

            return new EnvironmentHealthReport(
                ScannedAt: DateTimeOffset.Now,
                Agents: agentsTask.Result,
                Terminals: terminalsTask.Result,
                ActiveTerminalHostMode: activeHostMode,
                ActiveTerminalId: activeTerminalId,
                Explorer: explorerSummary,
                Hotkey: hotkeySummary,
                CliAlias: cliAlias);
        }, ct);
    }

    public static CliAliasHealthSummary InspectCliAlias(
        ExplorerIntegrationStatus explorerStatus,
        WindowsCommandShimResolver shimResolver)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (explorerStatus.State == ExplorerIntegrationState.Registered &&
            explorerStatus.ActiveMode == ExplorerIntegrationMode.SparsePackage)
        {
            var sparseAlias = Path.Combine(localAppData, "Microsoft", "WindowsApps", "agenthere.exe");
            if (File.Exists(sparseAlias))
            {
                return new CliAliasHealthSummary(CliAliasHealthKind.SparsePackageAlias, sparseAlias);
            }
        }

        if (File.Exists(CliAliasRegistration.AliasFilePath))
        {
            var resolved = shimResolver.LocateExecutable("agenthere");
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                return new CliAliasHealthSummary(CliAliasHealthKind.ClassicCmdWrapper, resolved);
            }

            return new CliAliasHealthSummary(CliAliasHealthKind.ClassicCmdWrapper, CliAliasRegistration.AliasFilePath);
        }

        var locatedOnPath = shimResolver.LocateExecutable("agenthere");
        if (!string.IsNullOrWhiteSpace(locatedOnPath))
        {
            var isWindowsApps = locatedOnPath.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase);
            return new CliAliasHealthSummary(
                isWindowsApps ? CliAliasHealthKind.SparsePackageAlias : CliAliasHealthKind.ClassicCmdWrapper,
                locatedOnPath);
        }

        return new CliAliasHealthSummary(CliAliasHealthKind.Unavailable, null);
    }

    private IReadOnlyList<AgentHealthItem> ProbeAgents(LauncherConfigSnapshot snapshot, CancellationToken ct)
    {
        var list = new List<AgentHealthItem>(snapshot.BuiltInPresets.Count + snapshot.CustomTargets.Count);

        foreach (var preset in snapshot.BuiltInPresets)
        {
            ct.ThrowIfCancellationRequested();
            var probe = _targetProber.Probe(preset.Preset, preset.ExecutableOverride);
            var effectiveExe = !string.IsNullOrWhiteSpace(preset.ExecutableOverride)
                ? preset.ExecutableOverride!
                : preset.Preset.Executable;

            var isPrefillOnly = !preset.Preset.LaunchCapabilities.SupportsAutoSend &&
                preset.Preset.LaunchCapabilities.SupportsPrefillOnOpen;

            list.Add(new AgentHealthItem(
                Id: preset.Preset.Id,
                DisplayName: preset.Preset.DisplayName,
                IsDesktopApp: preset.Preset.IsDesktopApp,
                IsCustom: false,
                Enabled: preset.Enabled,
                IsDetected: probe.Found,
                LocatedPath: probe.LocatedPath,
                ProtocolScheme: preset.Preset.ProtocolScheme,
                EffectiveExecutable: effectiveExe,
                HasExecutableOverride: !string.IsNullOrWhiteSpace(preset.ExecutableOverride),
                IsPrefillOnly: isPrefillOnly));
        }

        foreach (var custom in snapshot.CustomTargets)
        {
            ct.ThrowIfCancellationRequested();
            var probe = _targetProber.Probe(custom);
            var isPrefillOnly = !custom.LaunchCapabilities.SupportsAutoSend &&
                custom.LaunchCapabilities.SupportsPrefillOnOpen;

            list.Add(new AgentHealthItem(
                Id: custom.Id,
                DisplayName: custom.DisplayName,
                IsDesktopApp: custom.IsDesktopApp,
                IsCustom: true,
                Enabled: true,
                IsDetected: probe.Found,
                LocatedPath: probe.LocatedPath,
                ProtocolScheme: custom.ProtocolScheme,
                EffectiveExecutable: custom.Executable,
                HasExecutableOverride: false,
                IsPrefillOnly: isPrefillOnly));
        }

        return list;
    }

    private IReadOnlyList<TerminalHealthItem> ProbeTerminals(AppSettings settings, string conhostLabel, CancellationToken ct)
    {
        var activeMode = TerminalHostModes.Normalize(settings.TerminalHostMode);
        var activeClassic = ClassicTerminalTypes.Normalize(settings.ClassicTerminalType);
        var activeAgentEnv = AgentTerminalEnvironments.Normalize(settings.AgentTerminalEnvironment);

        var classicDefs = new (string Id, string Label)[]
        {
            (ClassicTerminalTypes.WindowsTerminal, "Windows Terminal"),
            (ClassicTerminalTypes.WezTerm, "WezTerm"),
            (ClassicTerminalTypes.Alacritty, "Alacritty"),
            (ClassicTerminalTypes.Tabby, "Tabby"),
            (ClassicTerminalTypes.Conhost, conhostLabel),
        };

        var agentEnvDefs = new (string Id, string Label)[]
        {
            (AgentTerminalEnvironments.Herdr, "Herdr"),
            (AgentTerminalEnvironments.Kero, "Kero"),
            (AgentTerminalEnvironments.Tern, "Tern"),
        };

        var results = new List<TerminalHealthItem>(classicDefs.Length + agentEnvDefs.Length);

        foreach (var (id, label) in classicDefs)
        {
            ct.ThrowIfCancellationRequested();
            var overridePath = settings.GetTerminalPathOverride(id);
            var probe = _terminalHostProber.LocateStandardTerminal(id, overridePath);
            var isSelected = string.Equals(activeMode, TerminalHostModes.Classic, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(activeClassic, id, StringComparison.OrdinalIgnoreCase);

            results.Add(new TerminalHealthItem(
                Id: id,
                DisplayName: label,
                HostMode: TerminalHostModes.Classic,
                IsSelected: isSelected,
                IsDetected: probe.Found,
                LocatedPath: probe.LocatedPath,
                HasOverride: probe.HasOverride));
        }

        foreach (var (id, label) in agentEnvDefs)
        {
            ct.ThrowIfCancellationRequested();
            var overridePath = settings.GetTerminalPathOverride(id);
            var probe = _terminalHostProber.LocateAgentEnvironment(id, overridePath);
            var isSelected = string.Equals(activeMode, TerminalHostModes.AgentEnvironment, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(activeAgentEnv, id, StringComparison.OrdinalIgnoreCase);

            results.Add(new TerminalHealthItem(
                Id: id,
                DisplayName: label,
                HostMode: TerminalHostModes.AgentEnvironment,
                IsSelected: isSelected,
                IsDetected: probe.Found,
                LocatedPath: probe.LocatedPath,
                HasOverride: probe.HasOverride));
        }

        return results;
    }

    private static HotkeyHealthKind MapHotkeyKind(HotkeyRegistrationStatusKind status) => status switch
    {
        HotkeyRegistrationStatusKind.Registered => HotkeyHealthKind.Registered,
        HotkeyRegistrationStatusKind.Conflict => HotkeyHealthKind.Conflict,
        HotkeyRegistrationStatusKind.InvalidGesture => HotkeyHealthKind.InvalidGesture,
        HotkeyRegistrationStatusKind.Failed => HotkeyHealthKind.Failed,
        _ => HotkeyHealthKind.Disabled,
    };
}
