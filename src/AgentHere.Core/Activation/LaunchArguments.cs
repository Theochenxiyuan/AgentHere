namespace AgentHere.Core.Activation;

public sealed record LaunchArguments(
    bool StartInBackground,
    int? OpenSettingsTabIndex,
    string? ExplorerRepairResultPath,
    CommandLineLaunchOptions CommandLine,
    bool RegisterExplorer,
    bool EnableAutoStart,
    bool UnregisterExplorer,
    string? ExplorerMode = null,
    bool AfterUpdate = false,
    bool Welcome = false,
    bool RefreshExplorer = false,
    bool SyncCliAlias = false,
    bool EnableSendTo = false)
{
    public static LaunchArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return new LaunchArguments(
            StartInBackground: ContainsFlag(args, "--background"),
            OpenSettingsTabIndex: TryParseOpenSettingsTabIndex(args),
            ExplorerRepairResultPath: TryParseFlagValue(args, "--explorer-repair-result="),
            CommandLine: CommandLineLaunchOptions.Parse(args),
            RegisterExplorer: ContainsFlag(args, "--register-explorer"),
            EnableAutoStart: ContainsFlag(args, "--enable-autostart"),
            UnregisterExplorer: ContainsFlag(args, "--unregister-explorer"),
            ExplorerMode: TryParseFlagValue(args, "--explorer-mode="),
            AfterUpdate: ContainsFlag(args, "--after-update"),
            Welcome: ContainsFlag(args, "--welcome"),
            RefreshExplorer: ContainsFlag(args, "--refresh-explorer"),
            SyncCliAlias: ContainsFlag(args, "--sync-cli-alias"),
            EnableSendTo: ContainsFlag(args, "--enable-send-to"));
    }

    public static int? TryParseOpenSettingsTabIndex(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        foreach (var arg in args)
        {
            if (string.Equals(arg, "--open-settings", StringComparison.OrdinalIgnoreCase))
            {
                return SettingsSections.Agents;
            }

            if (arg is not null && arg.StartsWith("--open-settings=", StringComparison.OrdinalIgnoreCase))
            {
                var section = arg["--open-settings=".Length..].Trim();
                return section.ToLowerInvariant() switch
                {
                    "history" => SettingsSections.History,
                    "agents" => SettingsSections.Agents,
                    "templates" => SettingsSections.Templates,
                    "activation" or "launcher" => SettingsSections.Activation,
                    "shortcuts" or "hotkeys" => SettingsSections.Shortcuts,
                    "folders" or "directories" => SettingsSections.Folders,
                    "input" or "prompt" or "attachments" => SettingsSections.InputPrompt,
                    "terminal" => SettingsSections.Terminal,
                    "appearance" => SettingsSections.Appearance,
                    "general" or "explorer" => SettingsSections.General,
                    "about" or "data" => SettingsSections.About,
                    _ => SettingsSections.Agents,
                };
            }
        }

        return null;
    }

    public static string? TryParseFlagValue(IReadOnlyList<string> args, string prefix)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrEmpty(prefix);

        foreach (var arg in args)
        {
            if (arg is not null && arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var value = arg[prefix.Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        return null;
    }

    private static bool ContainsFlag(IReadOnlyList<string> args, string flag)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
