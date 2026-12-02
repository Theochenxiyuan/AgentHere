using System.Text.Json.Serialization;

namespace AgentHere.Core.Config;

public static class TargetTransports
{
    public const string TerminalCli = "terminal-cli";
    public const string OpenCodeDesktop = "opencode-desktop";
    public const string OpenChamberDesktop = "openchamber-desktop";

    public static bool IsDesktopApp(string? transport) =>
        !string.IsNullOrWhiteSpace(transport) &&
        !string.Equals(transport, TerminalCli, StringComparison.OrdinalIgnoreCase);
}

public sealed record TargetProfile
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Transport { get; init; } = TargetTransports.TerminalCli;
    public string Executable { get; init; } = string.Empty;
    public string? ProtocolScheme { get; init; }
    public string PromptMode { get; init; } = "positional";
    public string? PromptFlag { get; init; }
    public string? EndOfOptionsSeparator { get; init; }
    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
    public bool IsCustom { get; init; }

    [JsonIgnore]
    public bool IsDesktopApp => TargetTransports.IsDesktopApp(Transport);

    [JsonIgnore]
    public bool HasExecutableOverride { get; init; }
}

public sealed record PresetTargetConfig
{
    public bool Enabled { get; init; } = true;
    public int Order { get; init; }
    public string? ExecutableOverride { get; init; }
    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
}

public sealed record ResolvedPresetTarget(
    TargetProfile Preset,
    bool Enabled,
    int Order,
    bool IsDetected,
    string? LocatedPath,
    string? ExecutableOverride,
    IReadOnlyList<string> ExtraArgs)
{
    public TargetProfile ToEffectiveProfile()
    {
        var effectiveExe = string.IsNullOrWhiteSpace(ExecutableOverride)
            ? Preset.Executable
            : ExecutableOverride.Trim();
        var mergedArgs = Preset.ExtraArgs.Count == 0
            ? ExtraArgs
            : [.. Preset.ExtraArgs, .. ExtraArgs];

        return Preset with
        {
            Executable = effectiveExe,
            ExtraArgs = mergedArgs,
            HasExecutableOverride = !string.IsNullOrWhiteSpace(ExecutableOverride),
        };
    }
}

public sealed record PromptTemplate
{
    public string Trigger { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Template { get; init; } = string.Empty;
}

public sealed record AppSettings
{
    public string? LastTargetId { get; init; }
    public bool ShowTrayIcon { get; init; } = true;
    public bool AutoStart { get; init; }
    public bool HideOnDeactivate { get; init; } = true;
    public string ThemeMode { get; init; } = AppThemeModes.System;
    public Dictionary<string, PresetTargetConfig> Presets { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class AppThemeModes
{
    public const string System = "system";
    public const string Dark = "dark";
    public const string Light = "light";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, Dark, StringComparison.OrdinalIgnoreCase))
        {
            return Dark;
        }

        if (string.Equals(value, Light, StringComparison.OrdinalIgnoreCase))
        {
            return Light;
        }

        return System;
    }
}
