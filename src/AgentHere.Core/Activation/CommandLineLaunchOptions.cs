namespace AgentHere.Core.Activation;

/// <summary>
/// Launcher options passed on the command line by the <c>agenthere</c> alias, the Send to menu, or other tools:
/// <c>agenthere [path...] [--dir &lt;folder&gt;] [--files &lt;path...&gt;] [--prompt &lt;text&gt;] [--target &lt;agent&gt;] [--template &lt;trigger&gt;]</c>.
/// Values are raw; <see cref="CommandLineLaunchResolver"/> turns them into a working folder and attachments.
/// </summary>
public sealed record CommandLineLaunchOptions(
    string? Directory,
    IReadOnlyList<string> Paths,
    string? Prompt,
    string? Target,
    string? Template)
{
    private const string EndOfOptions = "--";
    private const string FilesFlag = "--files";
    private const string ActivationFileFlag = "--activation-file";
    private static readonly string[] DirectoryFlags = ["--dir", "--cwd"];
    private static readonly string[] PromptFlags = ["--prompt"];
    private static readonly string[] TargetFlags = ["--target"];
    private static readonly string[] TemplateFlags = ["--template"];

    public static CommandLineLaunchOptions Empty { get; } = new(null, [], null, null, null);

    public static CommandLineLaunchOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? directory = null;
        string? prompt = null;
        string? target = null;
        string? template = null;
        var paths = new List<string>();
        var onlyPathsFollow = false;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (onlyPathsFollow)
            {
                AddPath(paths, arg);
                continue;
            }

            if (string.Equals(arg, EndOfOptions, StringComparison.Ordinal))
            {
                onlyPathsFollow = true;
                continue;
            }

            if (string.Equals(arg, ActivationFileFlag, StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (TryReadValue(args, ref i, DirectoryFlags, out var directoryValue))
            {
                directory = CleanName(directoryValue);
                continue;
            }

            if (TryReadValue(args, ref i, PromptFlags, out var promptValue))
            {
                prompt = CleanPrompt(promptValue);
                continue;
            }

            if (TryReadValue(args, ref i, TargetFlags, out var targetValue))
            {
                target = CleanName(targetValue);
                continue;
            }

            if (TryReadValue(args, ref i, TemplateFlags, out var templateValue))
            {
                template = CleanName(templateValue);
                continue;
            }

            if (string.Equals(arg, FilesFlag, StringComparison.OrdinalIgnoreCase))
            {
                while (i + 1 < args.Count && !IsOptionLike(args[i + 1]))
                {
                    i++;
                    AddPath(paths, args[i]);
                }

                continue;
            }

            if (arg.StartsWith(FilesFlag + "=", StringComparison.OrdinalIgnoreCase))
            {
                AddPath(paths, arg[(FilesFlag.Length + 1)..]);
                continue;
            }

            if (arg.StartsWith('-'))
            {
                // Other switches (--background, --welcome, installer flags) are handled by LaunchArguments.
                continue;
            }

            AddPath(paths, arg);
        }

        return new CommandLineLaunchOptions(directory, paths, prompt, target, template);
    }

    /// <summary>Reads <c>--flag value</c> or <c>--flag=value</c>; a following token that starts with "--" is not taken as the value.</summary>
    private static bool TryReadValue(IReadOnlyList<string> args, ref int index, string[] flags, out string? value)
    {
        var arg = args[index];
        foreach (var flag in flags)
        {
            if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase))
            {
                if (index + 1 < args.Count && !args[index + 1].StartsWith(EndOfOptions, StringComparison.Ordinal))
                {
                    index++;
                    value = args[index];
                }
                else
                {
                    value = null;
                }

                return true;
            }

            if (arg.StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase))
            {
                value = arg[(flag.Length + 1)..];
                return true;
            }
        }

        value = null;
        return false;
    }

    private static bool IsOptionLike(string? arg) =>
        !string.IsNullOrWhiteSpace(arg) && arg.TrimStart().StartsWith('-');

    private static void AddPath(List<string> paths, string? raw)
    {
        var cleaned = CleanName(raw);
        if (cleaned is not null)
        {
            paths.Add(cleaned);
        }
    }

    // Quotes are trimmed because cmd wrappers can leave them on paths that end with a backslash.
    private static string? CleanName(string? raw)
    {
        var cleaned = raw?.Trim().Trim('"').Trim();
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static string? CleanPrompt(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
}
