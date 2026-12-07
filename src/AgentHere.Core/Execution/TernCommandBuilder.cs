using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

/// <summary>
/// Builds `tern` CLI arguments. Tern runs every launched command through the user's login shell,
/// which re-quotes argv without escaping embedded quotes, so the target command is wrapped into a
/// Windows PowerShell -EncodedCommand whose Base64 payload survives any login shell unchanged.
/// </summary>
public static partial class TernCommandBuilder
{
    public const string LauncherShell = "powershell.exe";

    // Stays below cmd.exe's 8191-character command line limit once Tern and the login shell wrap it.
    public const int MaxInlineEncodedCommandLength = 6_000;

    public static IReadOnlyList<string> BuildNewTabArguments(string? cwd, IReadOnlyList<string> shellSafeCommand)
    {
        ArgumentNullException.ThrowIfNull(shellSafeCommand);

        var args = new List<string>(5 + shellSafeCommand.Count) { "new", "tab" };
        if (!string.IsNullOrWhiteSpace(cwd))
        {
            args.Add("--cwd");
            args.Add(cwd);
        }

        args.Add("--json");
        args.Add("--");
        args.AddRange(shellSafeCommand);
        return args;
    }

    public static IReadOnlyList<string> BuildWindowLaunchArguments(IReadOnlyList<string> shellSafeCommand)
    {
        ArgumentNullException.ThrowIfNull(shellSafeCommand);
        return ["-e", .. shellSafeCommand];
    }

    public static IReadOnlyList<string> BuildFocusArguments(string blockId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blockId);
        return ["focus", blockId.Trim()];
    }

    public static IReadOnlyList<string> BuildListArguments() => ["ls", "--json"];

    public static IReadOnlyList<string> BuildShellSafeCommand(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        return [LauncherShell, "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", EncodePowerShellCommand(script)];
    }

    /// <summary>Script that runs the target in the current console and reports its exit code.</summary>
    public static string BuildLaunchScript(ExecutionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return BuildInvocation(payload.FileName, payload.Arguments) + "; exit $LASTEXITCODE";
    }

    /// <summary>Script body to store in a file when the inline encoded command would be too long.</summary>
    public static string BuildInvocation(string fileName, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        var sb = new StringBuilder("& ");
        sb.Append(QuotePowerShellLiteral(fileName));
        foreach (var argument in arguments)
        {
            sb.Append(' ').Append(QuotePowerShellLiteral(EscapeForLegacyNativeArgument(argument ?? string.Empty)));
        }

        return sb.ToString();
    }

    /// <summary>Script that loads the invocation from <paramref name="scriptPath"/>, deletes the file, then runs it.</summary>
    public static string BuildFileBootstrapScript(string scriptPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);
        var path = QuotePowerShellLiteral(scriptPath);
        return $"$p = {path}; $s = [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8); " +
            "Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue; " +
            "& ([ScriptBlock]::Create($s)); exit $LASTEXITCODE";
    }

    public static string EncodePowerShellCommand(string script) =>
        Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

    public static bool FitsInline(IReadOnlyList<string> shellSafeCommand) =>
        shellSafeCommand.Count > 0 && shellSafeCommand[^1].Length <= MaxInlineEncodedCommandLength;

    /// <summary>
    /// Windows PowerShell 5.1 passes native arguments by wrapping the ones that contain whitespace in
    /// double quotes and leaving everything else as is. Pre-escaping with the MSVC rules (minus the
    /// outer quotes PowerShell adds itself) makes the target receive the original text.
    /// </summary>
    public static string EscapeForLegacyNativeArgument(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0)
        {
            return "\"\"";
        }

        // PowerShell 5.1 treats a standalone --% as the stop-parsing token even when it is quoted.
        if (value == "--%")
        {
            return "\"--%\"";
        }

        var wrapped = value.Any(char.IsWhiteSpace);
        var sb = new StringBuilder(value.Length + 8);
        var backslashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\')
            {
                backslashes++;
                continue;
            }

            if (ch == '"')
            {
                sb.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                sb.Append('\\', backslashes).Append(ch);
            }

            backslashes = 0;
        }

        sb.Append('\\', wrapped ? backslashes * 2 : backslashes);
        return sb.ToString();
    }

    public static string QuotePowerShellLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var sb = new StringBuilder(value.Length + 2).Append('\'');
        foreach (var ch in value)
        {
            if (ch is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B')
            {
                sb.Append(ch);
            }

            sb.Append(ch);
        }

        return sb.Append('\'').ToString();
    }

    public static string? TryParseCreatedBlockId(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(stdout);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("block", out var block))
            {
                return block.ValueKind switch
                {
                    JsonValueKind.Number => block.GetRawText(),
                    JsonValueKind.String when !string.IsNullOrWhiteSpace(block.GetString()) => block.GetString()!.Trim(),
                    _ => null,
                };
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    public static string? TryExtractErrorMessage(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var trimmed = CommandPrefixRegex().Replace(output.Trim(), string.Empty).Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    [GeneratedRegex(@"^tern(?:\s+[A-Za-z][\w-]*){0,3}:\s*", RegexOptions.CultureInvariant)]
    private static partial Regex CommandPrefixRegex();
}
