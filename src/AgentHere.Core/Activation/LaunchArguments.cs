namespace AgentHere.Core.Activation;

public sealed record LaunchArguments(
    bool StartInBackground,
    int? OpenSettingsTabIndex,
    string? ExplorerRepairResultPath,
    string? DirectDirectory,
    bool RegisterExplorer,
    bool EnableAutoStart,
    bool UnregisterExplorer)
{
    public static LaunchArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return new LaunchArguments(
            StartInBackground: ContainsFlag(args, "--background"),
            OpenSettingsTabIndex: TryParseOpenSettingsTabIndex(args),
            ExplorerRepairResultPath: TryParseFlagValue(args, "--explorer-repair-result="),
            DirectDirectory: TryParseDirectDirectoryArgument(args),
            RegisterExplorer: ContainsFlag(args, "--register-explorer"),
            EnableAutoStart: ContainsFlag(args, "--enable-autostart"),
            UnregisterExplorer: ContainsFlag(args, "--unregister-explorer"));
    }

    public static int? TryParseOpenSettingsTabIndex(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        foreach (var arg in args)
        {
            if (string.Equals(arg, "--open-settings", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (arg is not null && arg.StartsWith("--open-settings=", StringComparison.OrdinalIgnoreCase))
            {
                var section = arg["--open-settings=".Length..].Trim();
                return section.ToLowerInvariant() switch
                {
                    "agents" => 0,
                    "templates" => 1,
                    "activation" or "launcher" => 2,
                    "terminal" => 3,
                    "appearance" => 4,
                    "general" or "about" or "data" or "explorer" => 5,
                    _ => 0,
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

    public static string? TryParseDirectDirectoryArgument(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (string.Equals(arg, "--activation-file", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (string.Equals(arg, "--dir", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--cwd", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    return args[i + 1].Trim().Trim('"');
                }

                return null;
            }

            if (arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--dir=".Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            if (arg.StartsWith("--cwd=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--cwd=".Length..].Trim().Trim('"');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            if (!arg.StartsWith('-'))
            {
                var candidate = arg.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    return candidate;
                }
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
