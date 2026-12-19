using System.Globalization;
using System.Text.Json.Serialization;

namespace AgentHere.Core.Config;

public static class TargetTransports
{
    public const string TerminalCli = "terminal-cli";
    public const string OpenCodeDesktop = "opencode-desktop";
    public const string OpenChamberDesktop = "openchamber-desktop";
    public const string DesktopDeepLink = "desktop-deeplink";

    public static bool IsDesktopApp(string? transport) =>
        !string.IsNullOrWhiteSpace(transport) &&
        !string.Equals(transport, TerminalCli, StringComparison.OrdinalIgnoreCase);
}

public enum LauncherEntryKind
{
    ExplorerContextMenu = 0,
    QuickLaunch = 1,
}

public sealed record TargetLaunchCapabilities(
    bool SupportsAutoSend,
    bool SupportsPrefillOnOpen,
    bool SupportsModelSelection = false,
    bool SupportsOpenAgent = true,
    bool RequiresWorkingDirectory = true)
{
    public static TargetLaunchCapabilities For(TargetProfile target, string? launchModeId = null)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (string.Equals(target.Transport, TargetTransports.OpenCodeDesktop, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase))
        {
            return new TargetLaunchCapabilities(
                SupportsAutoSend: true,
                SupportsPrefillOnOpen: false,
                SupportsModelSelection: true,
                SupportsOpenAgent: true,
                RequiresWorkingDirectory: target.RequiresWorkingDirectory);
        }

        var activeMode = target.ResolveLaunchMode(launchModeId);
        var effectivePromptMode = !string.IsNullOrWhiteSpace(activeMode?.PromptMode)
            ? activeMode.PromptMode
            : target.PromptMode;
        var effectiveModelFlag = !string.IsNullOrWhiteSpace(activeMode?.ModelFlag)
            ? activeMode.ModelFlag
            : target.ModelFlag;
        var supportsModelSelection = !string.IsNullOrWhiteSpace(effectiveModelFlag);
        var supportsOpenAgent = activeMode?.SupportsOpenAgent ?? true;

        if (string.Equals(effectivePromptMode, "deeplink-prefill", StringComparison.OrdinalIgnoreCase))
        {
            return new TargetLaunchCapabilities(
                SupportsAutoSend: false,
                SupportsPrefillOnOpen: true,
                SupportsModelSelection: supportsModelSelection,
                SupportsOpenAgent: supportsOpenAgent,
                RequiresWorkingDirectory: target.RequiresWorkingDirectory);
        }

        if (string.Equals(effectivePromptMode, "clipboard", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(effectivePromptMode, "none", StringComparison.OrdinalIgnoreCase))
        {
            return new TargetLaunchCapabilities(
                SupportsAutoSend: false,
                SupportsPrefillOnOpen: false,
                SupportsModelSelection: supportsModelSelection,
                SupportsOpenAgent: supportsOpenAgent,
                RequiresWorkingDirectory: target.RequiresWorkingDirectory);
        }

        return new TargetLaunchCapabilities(
            SupportsAutoSend: true,
            SupportsPrefillOnOpen: false,
            SupportsModelSelection: supportsModelSelection,
            SupportsOpenAgent: supportsOpenAgent,
            RequiresWorkingDirectory: target.RequiresWorkingDirectory);
    }
}

public sealed record CliLaunchModeOption
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public IReadOnlyList<string> PrefixArgs { get; init; } = [];
    public string? PromptMode { get; init; }
    public string? PromptFlag { get; init; }
    public string? EndOfOptionsSeparator { get; init; }
    public bool SupportsOpenAgent { get; init; } = true;
    public bool HoldOnExit { get; init; }
    public string? ModelFlag { get; init; }
}

public sealed record ModelOption
{
    public string Id { get; init; } = string.Empty;
    public string? Label { get; init; }

    [JsonIgnore]
    public string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? Id : Label.Trim();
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
    public string? ModelFlag { get; init; }
    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
    public IReadOnlyList<CliLaunchModeOption> LaunchModes { get; init; } = [];
    public IReadOnlyList<ModelOption> Models { get; init; } = [];
    public bool IsCustom { get; init; }
    public bool RequiresWorkingDirectory { get; init; } = true;

    [JsonIgnore]
    public bool IsDesktopApp => TargetTransports.IsDesktopApp(Transport);

    [JsonIgnore]
    public bool HasExecutableOverride { get; init; }

    [JsonIgnore]
    public string? LastModelId { get; init; }

    [JsonIgnore]
    public string? LastLaunchModeId { get; init; }

    [JsonIgnore]
    public bool HasMultipleLaunchModes => LaunchModes.Count > 1;

    [JsonIgnore]
    public bool SupportsAnyModelSelection =>
        LaunchCapabilities.SupportsModelSelection ||
        !string.IsNullOrWhiteSpace(ModelFlag) ||
        LaunchModes.Any(m => !string.IsNullOrWhiteSpace(m.ModelFlag));

    [JsonIgnore]
    public bool SupportsModelSelectionInAllModes =>
        IsDesktopApp
            ? LaunchCapabilities.SupportsModelSelection
            : !string.IsNullOrWhiteSpace(ModelFlag) ||
              (LaunchModes.Count > 0 && LaunchModes.All(m => !string.IsNullOrWhiteSpace(m.ModelFlag)));

    [JsonIgnore]
    public bool RequiresProviderModelPrefix =>
        IsDesktopApp ||
        string.Equals(Id, "opencode", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public TargetLaunchCapabilities LaunchCapabilities => TargetLaunchCapabilities.For(this);

    public TargetLaunchCapabilities GetLaunchCapabilities(string? launchModeId = null) =>
        TargetLaunchCapabilities.For(this, launchModeId);

    public CliLaunchModeOption? ResolveLaunchMode(string? modeId = null)
    {
        if (LaunchModes.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(modeId))
        {
            var matched = LaunchModes.FirstOrDefault(m =>
                string.Equals(m.Id, modeId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return matched;
            }
        }

        if (!string.IsNullOrWhiteSpace(LastLaunchModeId))
        {
            var saved = LaunchModes.FirstOrDefault(m =>
                string.Equals(m.Id, LastLaunchModeId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (saved is not null)
            {
                return saved;
            }
        }

        return LaunchModes[0];
    }
}

public sealed record PresetTargetConfig
{
    public bool Enabled { get; init; } = true;
    public int Order { get; init; }
    public string? ExecutableOverride { get; init; }
    public IReadOnlyList<string> ExtraArgs { get; init; } = [];
    public IReadOnlyList<ModelOption> Models { get; init; } = [];
    public string? LastModelId { get; init; }
    public string? LastLaunchModeId { get; init; }
}

public sealed record ResolvedPresetTarget(
    TargetProfile Preset,
    bool Enabled,
    int Order,
    bool IsDetected,
    string? LocatedPath,
    string? ExecutableOverride,
    IReadOnlyList<string> ExtraArgs,
    IReadOnlyList<ModelOption>? Models = null,
    string? LastModelId = null,
    string? LastLaunchModeId = null)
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
            Models = Models ?? [],
            LastModelId = string.IsNullOrWhiteSpace(LastModelId) ? null : LastModelId.Trim(),
            LastLaunchModeId = string.IsNullOrWhiteSpace(LastLaunchModeId) ? null : LastLaunchModeId.Trim(),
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

    // Explicit null distinguishes a cleared rule from a built-in saved before rules existed.
    internal bool HasSuggestionSetting { get; private init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public TemplateSuggestRule? SuggestWhen
    {
        get;
        init
        {
            HasSuggestionSetting = true;
            field = TemplateSuggestRule.Normalize(value);
        }
    }
}

public sealed record AppSettings
{
    public const string DefaultContextMenuTitle = "Ask Agent Here";
    public const int MaxContextMenuTitleLength = 64;
    public const string DefaultGlobalHotkeyGesture = "Alt+Space";
    public const int MaxDefaultPromptInstructionsLength = 2000;

    public string? LastTargetId { get; init; }
    public string? LastQuickLaunchTargetId { get; init; }
    public string? ExplorerDefaultTargetId { get; init; }
    public string? QuickLaunchDefaultTargetId { get; init; }
    public bool GlobalHotkeyEnabled { get; init; }
    public string GlobalHotkeyGesture { get; init; } = DefaultGlobalHotkeyGesture;
    public IReadOnlyDictionary<string, string>? LauncherShortcuts
    {
        get;
        init => field = LauncherShortcutMap.NormalizeOverrides(value);
    }
    public string? QuickLaunchDefaultDirectory { get; init; }
    public IReadOnlyList<string> FavoriteDirectories { get; init; } = [];
    public bool PrioritizeMatchingTemplates { get; init; } = true;
    public bool CaptureSelectionOnHotkey { get; init; } = true;
    public bool AllowClipboardFallbackOnHotkey { get; init; }
    public bool CaptureFileSelectionOnHotkey { get; init; } = true;
    public bool ShowTrayIcon { get; init; } = true;
    public bool AutoStart { get; init; }
    public bool SendToShortcut { get; init; }
    public bool AutoCheckUpdates { get; init; } = true;
    public bool HideOnDeactivate { get; init; } = true;
    public string PastedImageLocation { get; init; } = PastedImageLocations.Workspace;
    public bool CollapseLongPastedText { get; init; } = true;
    public bool ClipboardImageHintEnabled { get; init; } = true;
    public int ClipboardImageAutoAttachSeconds { get; init; } = ClipboardImageAutoAttachWindows.Never;
    public bool ClipboardImageHintWhileOpen { get; init; }
    public bool InlinePrintOutputEnabled { get; init; } = true;
    public string? DefaultPromptInstructions { get; init; }
    public string? PromptHistoryRetention { get; init; }

    /// <summary>Also keeps the final text of one-shot runs shown in the launcher with their history entries.</summary>
    public bool PromptHistorySaveInlineOutput { get; init; }

    /// <summary>Legacy boolean toggle from v1.0.x; only read to seed <see cref="PromptHistoryRetention"/> and dropped on save.</summary>
    public bool? PromptHistoryEnabled { get; init; }

    [JsonIgnore]
    public bool IsPromptHistoryEnabled => PromptHistoryRetentionModes.IsEnabled(PromptHistoryRetention);

    public string? ContextMenuTitle { get; init; }
    public string ThemeMode { get; init; } = AppThemeModes.System;
    public string Language { get; init; } = AppLanguageModes.System;
    public string? ContextMenuPlacementMode { get; init; }
    public string? QuickLaunchPlacementMode { get; init; }

    /// <summary>Single placement setting from v1.0.x; only read to seed the per-entry modes and dropped on save.</summary>
    public string? LauncherPlacementMode { get; init; }
    public string LauncherWidth { get; init; } = LauncherWidthModes.Standard;
    public int UiScale { get; init; } = UiScaleLevels.Default;
    public int LauncherBackgroundOpacity { get; init; } = LauncherBackgroundOpacityLevels.Default;
    public string TerminalHostMode { get; init; } = TerminalHostModes.Classic;
    public string ClassicTerminalType { get; init; } = ClassicTerminalTypes.WindowsTerminal;
    public string AgentTerminalEnvironment { get; init; } = AgentTerminalEnvironments.Herdr;
    public Dictionary<string, string> TerminalPathOverrides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string HerdrOpenBehavior { get; init; } = HerdrOpenBehaviors.ReuseSpaceTab;
    public string TerminalWindowBehavior { get; init; } = TerminalWindowBehaviors.NewTab;
    public string NonInteractiveExitBehavior { get; init; } = NonInteractiveExitBehaviors.AlwaysHold;
    public Dictionary<string, PresetTargetConfig> Presets { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public static string? NormalizeOptionalId(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string? NormalizeOptionalDirectory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        try
        {
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                ? full
                : Path.TrimEndingDirectorySeparator(full);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return trimmed;
        }
    }

    public static string? NormalizeContextMenuTitle(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxContextMenuTitleLength)
        {
            trimmed = trimmed[..MaxContextMenuTitleLength].TrimEnd();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    public static string? NormalizeDefaultPromptInstructions(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
        if (normalized.Length > MaxDefaultPromptInstructionsLength)
        {
            normalized = normalized[..MaxDefaultPromptInstructionsLength].TrimEnd();
        }

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    public string ResolvePlacementMode(LauncherEntryKind entryKind) =>
        entryKind == LauncherEntryKind.QuickLaunch
            ? LauncherPlacementModes.Normalize(QuickLaunchPlacementMode, LauncherPlacementModes.DefaultQuickLaunch)
            : LauncherPlacementModes.Normalize(ContextMenuPlacementMode, LauncherPlacementModes.DefaultContextMenu);

    public string? GetTerminalPathOverride(string terminalId)
    {
        if (string.IsNullOrWhiteSpace(terminalId) || TerminalPathOverrides is null)
        {
            return null;
        }

        return TerminalPathOverrides.TryGetValue(terminalId, out var path) && !string.IsNullOrWhiteSpace(path)
            ? path.Trim()
            : null;
    }
}

public static class TerminalHostModes
{
    public const string Classic = "classic";
    public const string AgentEnvironment = "agent-env";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, AgentEnvironment, StringComparison.OrdinalIgnoreCase))
        {
            return AgentEnvironment;
        }

        return Classic;
    }
}

public static class ClassicTerminalTypes
{
    public const string WindowsTerminal = "windows-terminal";
    public const string WezTerm = "wezterm";
    public const string Alacritty = "alacritty";
    public const string Tabby = "tabby";
    public const string Conhost = "conhost";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, WezTerm, StringComparison.OrdinalIgnoreCase))
        {
            return WezTerm;
        }

        if (string.Equals(value, Alacritty, StringComparison.OrdinalIgnoreCase))
        {
            return Alacritty;
        }

        if (string.Equals(value, Tabby, StringComparison.OrdinalIgnoreCase))
        {
            return Tabby;
        }

        if (string.Equals(value, Conhost, StringComparison.OrdinalIgnoreCase))
        {
            return Conhost;
        }

        return WindowsTerminal;
    }
}

public static class AgentTerminalEnvironments
{
    public const string Herdr = "herdr";
    public const string Kero = "kero";
    public const string Tern = "tern";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, Kero, StringComparison.OrdinalIgnoreCase))
        {
            return Kero;
        }

        if (string.Equals(value, Tern, StringComparison.OrdinalIgnoreCase))
        {
            return Tern;
        }

        return Herdr;
    }
}

public static class HerdrOpenBehaviors
{
    public const string ReuseSpaceTab = "reuse-space-tab";
    public const string NewSpace = "new-space";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, NewSpace, StringComparison.OrdinalIgnoreCase))
        {
            return NewSpace;
        }

        return ReuseSpaceTab;
    }
}

public static class PastedImageLocations
{
    public const string Workspace = "workspace";
    public const string Temp = "temp";

    public static string Normalize(string? value) =>
        string.Equals(value, Temp, StringComparison.OrdinalIgnoreCase) ? Temp : Workspace;
}

/// <summary>How recently a clipboard image must have been copied to be attached without asking, in seconds.</summary>
public static class ClipboardImageAutoAttachWindows
{
    public const int Never = 0;

    public static IReadOnlyList<int> Options { get; } = [Never, 15, 30, 60];

    public static int Normalize(int seconds) => Options.Contains(seconds) ? seconds : Never;
}

public static class TerminalWindowBehaviors
{
    public const string NewTab = "new-tab";
    public const string NewWindow = "new-window";
    public const string SplitPane = "split-pane";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, NewWindow, StringComparison.OrdinalIgnoreCase))
        {
            return NewWindow;
        }

        if (string.Equals(value, SplitPane, StringComparison.OrdinalIgnoreCase))
        {
            return SplitPane;
        }

        return NewTab;
    }
}

public static class LauncherPlacementModes
{
    public const string AnchorCenter = "anchor-center";
    public const string CursorAbove = "cursor-above";
    public const string CursorBelow = "cursor-below";
    public const string PrimaryCenter = "primary-center";

    public const string DefaultContextMenu = CursorAbove;
    public const string DefaultQuickLaunch = AnchorCenter;

    public static bool IsNearCursor(string? value) =>
        string.Equals(value, CursorAbove, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, CursorBelow, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? value, string defaultMode = AnchorCenter)
    {
        if (string.Equals(value, AnchorCenter, StringComparison.OrdinalIgnoreCase))
        {
            return AnchorCenter;
        }

        if (string.Equals(value, CursorAbove, StringComparison.OrdinalIgnoreCase))
        {
            return CursorAbove;
        }

        if (string.Equals(value, CursorBelow, StringComparison.OrdinalIgnoreCase))
        {
            return CursorBelow;
        }

        if (string.Equals(value, PrimaryCenter, StringComparison.OrdinalIgnoreCase))
        {
            return PrimaryCenter;
        }

        return defaultMode;
    }
}

public static class LauncherWidthModes
{
    public const string Compact = "compact";
    public const string Standard = "standard";
    public const string Wide = "wide";
    public const string ExtraWide = "extra-wide";

    public const double StandardWindowWidth = 648;

    public static string Normalize(string? value)
    {
        if (string.Equals(value, Compact, StringComparison.OrdinalIgnoreCase))
        {
            return Compact;
        }

        if (string.Equals(value, Wide, StringComparison.OrdinalIgnoreCase))
        {
            return Wide;
        }

        if (string.Equals(value, ExtraWide, StringComparison.OrdinalIgnoreCase))
        {
            return ExtraWide;
        }

        return Standard;
    }

    /// <summary>Unscaled launcher window width in DIPs, including the shadow margin.</summary>
    public static double GetWindowWidth(string? value) => Normalize(value) switch
    {
        Compact => 576,
        Wide => 760,
        ExtraWide => 880,
        _ => StandardWindowWidth,
    };
}

/// <summary>App-wide UI scale in percent, applied on top of the Windows display scaling.</summary>
public static class UiScaleLevels
{
    public const int Minimum = 90;
    public const int Maximum = 150;
    public const int Default = 100;

    public static IReadOnlyList<int> Options { get; } = [90, 100, 110, 125, 150];

    public static int Normalize(int value)
    {
        var clamped = Math.Clamp(value, Minimum, Maximum);
        return Options.MinBy(option => Math.Abs(option - clamped));
    }

    public static double GetScale(int value) => Normalize(value) / 100d;
}

public static class LauncherBackgroundOpacityLevels
{
    public const int Minimum = 70;
    public const int Maximum = 100;
    public const int Default = Maximum;

    public static IReadOnlyList<int> Options { get; } = [100, 95, 90, 85, 80, 70];

    public static int Normalize(int value) => Math.Clamp(value, Minimum, Maximum);

    public static int SnapToOption(int value)
    {
        var normalized = Normalize(value);
        return Options.MinBy(option => Math.Abs(option - normalized));
    }
}

public static class NonInteractiveExitBehaviors
{
    public const string AlwaysHold = "always-hold";
    public const string HoldOnError = "hold-on-error";
    public const string AutoClose = "auto-close";

    public static string Normalize(string? value)
    {
        if (string.Equals(value, HoldOnError, StringComparison.OrdinalIgnoreCase))
        {
            return HoldOnError;
        }

        if (string.Equals(value, AutoClose, StringComparison.OrdinalIgnoreCase))
        {
            return AutoClose;
        }

        return AlwaysHold;
    }
}

public static class PromptHistoryRetentionModes
{
    public const string Off = "off";
    public const string Hours24 = "24h";
    public const string Days7 = "7d";
    public const string Days30 = "30d";
    public const string Forever = "forever";
    public const string Default = Forever;

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Default;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            Off => Off,
            Hours24 => Hours24,
            Days7 => Days7,
            Days30 => Days30,
            Forever => Forever,
            _ => Default,
        };
    }

    public static bool IsEnabled(string? value) =>
        !string.Equals(Normalize(value), Off, StringComparison.Ordinal);

    public static TimeSpan? GetMaxAge(string? value) =>
        Normalize(value) switch
        {
            Hours24 => TimeSpan.FromHours(24),
            Days7 => TimeSpan.FromDays(7),
            Days30 => TimeSpan.FromDays(30),
            _ => null,
        };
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

public static class AppLanguageModes
{
    public const string System = "system";
    public const string ZhCn = "zh-CN";
    public const string EnUs = "en-US";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return System;
        }

        var trimmed = value.Trim();
        if (trimmed.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("zh-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("zh_", StringComparison.OrdinalIgnoreCase))
        {
            return ZhCn;
        }

        if (trimmed.Equals("en", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("en-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("en_", StringComparison.OrdinalIgnoreCase))
        {
            return EnUs;
        }

        return System;
    }

    public static string ResolveEffectiveLanguage(string? configuredMode, CultureInfo? systemCulture = null)
    {
        var normalized = Normalize(configuredMode);
        if (string.Equals(normalized, ZhCn, StringComparison.OrdinalIgnoreCase))
        {
            return ZhCn;
        }

        if (string.Equals(normalized, EnUs, StringComparison.OrdinalIgnoreCase))
        {
            return EnUs;
        }

        var culture = systemCulture ?? CultureInfo.CurrentUICulture;
        return string.Equals(culture.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
            ? ZhCn
            : EnUs;
    }

    public static bool IsChinese(string? languageOrMode, CultureInfo? systemCulture = null) =>
        string.Equals(ResolveEffectiveLanguage(languageOrMode, systemCulture), ZhCn, StringComparison.OrdinalIgnoreCase);
}
