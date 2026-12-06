using System.Text.RegularExpressions;

namespace AgentHere.Core.Execution;

public sealed record ResolvedCommand(
    string FileName,
    IReadOnlyList<string> PrefixArguments,
    bool IsCmdFallback = false);

public sealed record CommandProbeResult(
    bool Found,
    string? LocatedPath,
    ResolvedCommand? Resolved);

public interface ICommandEnvironment
{
    bool FileExists(string path);
    string ReadAllText(string path);
    string? GetEnvironmentVariable(string name);
}

public static class EnvironmentPathMerger
{
    public static string Merge(params string?[] pathValues)
    {
        if (pathValues is null || pathValues.Length == 0)
        {
            return string.Empty;
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawValue in pathValues)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            var segments = rawValue.Split(
                Path.PathSeparator,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var segment in segments)
            {
                var cleaned = segment.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(cleaned))
                {
                    continue;
                }

                var key = NormalizeDedupeKey(cleaned);
                if (seen.Add(key))
                {
                    result.Add(cleaned);
                }
            }
        }

        return string.Join(Path.PathSeparator, result);
    }

    private static string NormalizeDedupeKey(string directory)
    {
        var trimmed = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            return trimmed + Path.DirectorySeparatorChar;
        }

        return trimmed.Length == 0 ? directory : trimmed;
    }
}

public sealed class SystemCommandEnvironment : ICommandEnvironment
{
    private const long RefreshThrottleMs = 2000;
    private readonly Lock _refreshLock = new();
    private long _lastPathRefreshTick;

    public static SystemCommandEnvironment Instance { get; } = new();

    public bool FileExists(string path) => File.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public string? GetEnvironmentVariable(string name)
    {
        if (OperatingSystem.IsWindows() &&
            string.Equals(name, "PATH", StringComparison.OrdinalIgnoreCase))
        {
            return RefreshProcessPath(force: false);
        }

        return Environment.GetEnvironmentVariable(name);
    }

    public string RefreshProcessPath(bool force = false)
    {
        var processPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process) ?? string.Empty;
        if (!OperatingSystem.IsWindows())
        {
            return processPath;
        }

        lock (_refreshLock)
        {
            var now = Environment.TickCount64;
            if (!force && _lastPathRefreshTick != 0 && now - _lastPathRefreshTick < RefreshThrottleMs)
            {
                return processPath;
            }

            try
            {
                var machinePath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine);
                var userPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User);
                var merged = EnvironmentPathMerger.Merge(machinePath, userPath, processPath);
                _lastPathRefreshTick = now;

                if (!string.IsNullOrWhiteSpace(merged) &&
                    !string.Equals(merged, processPath, StringComparison.Ordinal))
                {
                    Environment.SetEnvironmentVariable("PATH", merged, EnvironmentVariableTarget.Process);
                    return merged;
                }

                return string.IsNullOrWhiteSpace(merged) ? processPath : merged;
            }
            catch (Exception)
            {
                _lastPathRefreshTick = now;
                return processPath;
            }
        }
    }
}

public sealed partial class WindowsCommandShimResolver
{
    private static readonly string[] DefaultPathExtensions = [".COM", ".EXE", ".BAT", ".CMD"];
    private readonly ICommandEnvironment _env;

    public WindowsCommandShimResolver(ICommandEnvironment? environment = null)
    {
        _env = environment ?? SystemCommandEnvironment.Instance;
    }

    public ICommandEnvironment CommandEnvironment => _env;

    public void RefreshEnvironment()
    {
        if (_env is SystemCommandEnvironment systemEnv)
        {
            _ = systemEnv.RefreshProcessPath(force: true);
        }
    }

    public ResolvedCommand Resolve(string executable)
    {
        if (string.IsNullOrWhiteSpace(executable))
        {
            throw new ArgumentException("Executable cannot be empty.", nameof(executable));
        }

        var located = LocateExecutable(executable.Trim());
        if (located is null)
        {
            return new ResolvedCommand(executable.Trim(), []);
        }

        var extension = Path.GetExtension(located);
        if (!string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase))
        {
            return new ResolvedCommand(located, []);
        }

        return TryUnwrapCmdShim(located) ??
            new ResolvedCommand(ResolveCmdExe(), ["/d", "/s", "/c", located], IsCmdFallback: true);
    }

    public CommandProbeResult Probe(string executable)
    {
        if (string.IsNullOrWhiteSpace(executable))
        {
            return new CommandProbeResult(false, null, null);
        }

        var trimmed = executable.Trim();
        var located = LocateExecutable(trimmed);
        if (located is null)
        {
            return new CommandProbeResult(false, null, null);
        }

        return new CommandProbeResult(true, located, Resolve(trimmed));
    }

    public string? LocateExecutable(string executable)
    {
        var hasDirectorySeparator = executable.Contains('\\') || executable.Contains('/');
        var extensions = GetPathExtensions();

        if (Path.IsPathRooted(executable) || hasDirectorySeparator)
        {
            return FindMatchingFile(executable, extensions);
        }

        var pathVar = _env.GetEnvironmentVariable("PATH") ?? string.Empty;
        var directories = pathVar.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var dir in directories)
        {
            var candidate = Path.Combine(dir, executable);
            var matched = FindMatchingFile(candidate, extensions);
            if (matched is not null)
            {
                return matched;
            }
        }

        return null;
    }

    private string? FindMatchingFile(string candidatePath, IReadOnlyList<string> extensions)
    {
        var ext = Path.GetExtension(candidatePath);
        if (!string.IsNullOrEmpty(ext))
        {
            return _env.FileExists(candidatePath) ? Path.GetFullPath(candidatePath) : null;
        }

        foreach (var pathExt in extensions)
        {
            var withExt = candidatePath + pathExt.ToLowerInvariant();
            if (_env.FileExists(withExt))
            {
                return Path.GetFullPath(withExt);
            }

            var withOriginalCase = candidatePath + pathExt;
            if (!string.Equals(withOriginalCase, withExt, StringComparison.Ordinal) &&
                _env.FileExists(withOriginalCase))
            {
                return Path.GetFullPath(withOriginalCase);
            }
        }

        // Exact extensionless file check as last resort (not typical on Windows, skip npm bash shims)
        return null;
    }

    private IReadOnlyList<string> GetPathExtensions()
    {
        var raw = _env.GetEnvironmentVariable("PATHEXT");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return DefaultPathExtensions;
        }

        var parsed = raw
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(ext => ext.StartsWith('.'))
            .Where(ext => ext.Equals(".COM", StringComparison.OrdinalIgnoreCase)
                       || ext.Equals(".EXE", StringComparison.OrdinalIgnoreCase)
                       || ext.Equals(".CMD", StringComparison.OrdinalIgnoreCase)
                       || ext.Equals(".BAT", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return parsed.Length > 0 ? parsed : DefaultPathExtensions;
    }

    private ResolvedCommand? TryUnwrapCmdShim(string shimPath)
    {
        string content;
        try
        {
            content = _env.ReadAllText(shimPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var shimDir = Path.GetDirectoryName(shimPath) ?? string.Empty;
        var lines = content.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Scan from bottom up because the actual invocation line in npm/pnpm/scoop shims is at the end
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i];
            if (!line.Contains("%*", StringComparison.Ordinal))
            {
                continue;
            }

            // 1. npm node shim: ... "%_prog%" [flags...] "%dp0%\...\cli.js" %*
            var nodeMatch = NpmNodeShimRegex().Match(line);
            if (nodeMatch.Success)
            {
                var rawArgs = nodeMatch.Groups["args"].Value;
                var tokens = SplitCmdTokens(rawArgs)
                    .Select(token => ExpandDp0(token, shimDir))
                    .ToList();

                if (tokens.Count > 0)
                {
                    // Some packages (droid) publish an extensionless bin script; the shim still runs it with node.
                    var scriptToken = tokens.LastOrDefault(IsJavaScriptPath) ??
                        (Path.IsPathRooted(tokens[^1]) && !Path.HasExtension(tokens[^1]) ? tokens[^1] : null);
                    if (scriptToken is not null && _env.FileExists(scriptToken))
                    {
                        var nodeExe = ResolveNodeExecutable(shimDir);
                        if (nodeExe is not null)
                        {
                            return new ResolvedCommand(nodeExe, tokens);
                        }
                    }
                }
            }

            // 2. Direct .exe wrapper shim (e.g. opencode.cmd): "%dp0%\node_modules\@opencode\cli\bin\opencode.exe" [args...] %*
            var exeMatch = DirectExeShimRegex().Match(line);
            if (exeMatch.Success)
            {
                var rawExe = ExpandDp0(exeMatch.Groups["exe"].Value, shimDir);
                if (_env.FileExists(rawExe))
                {
                    var extraRaw = exeMatch.Groups["args"].Value;
                    var extraArgs = SplitCmdTokens(extraRaw)
                        .Select(token => ExpandDp0(token, shimDir))
                        .ToArray();
                    return new ResolvedCommand(rawExe, extraArgs);
                }
            }
        }

        return null;
    }

    private string? ResolveNodeExecutable(string shimDir)
    {
        var localNode = Path.Combine(shimDir, "node.exe");
        if (_env.FileExists(localNode))
        {
            return Path.GetFullPath(localNode);
        }

        return LocateExecutable("node.exe");
    }

    private string ResolveCmdExe()
    {
        var comSpec = _env.GetEnvironmentVariable("ComSpec");
        if (!string.IsNullOrWhiteSpace(comSpec) && _env.FileExists(comSpec))
        {
            return comSpec;
        }

        return "cmd.exe";
    }

    private static string ExpandDp0(string value, string shimDir)
    {
        var dirWithSep = shimDir.EndsWith('\\') ? shimDir : shimDir + "\\";
        var expanded = value
            .Replace("%dp0%\\", dirWithSep, StringComparison.OrdinalIgnoreCase)
            .Replace("%dp0%/", dirWithSep, StringComparison.OrdinalIgnoreCase)
            .Replace("%dp0%", dirWithSep, StringComparison.OrdinalIgnoreCase)
            .Replace("%~dp0\\", dirWithSep, StringComparison.OrdinalIgnoreCase)
            .Replace("%~dp0/", dirWithSep, StringComparison.OrdinalIgnoreCase)
            .Replace("%~dp0", dirWithSep, StringComparison.OrdinalIgnoreCase);

        if (Path.IsPathRooted(expanded))
        {
            try
            {
                return Path.GetFullPath(expanded);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return expanded;
            }
        }

        return expanded;
    }

    private static bool IsJavaScriptPath(string token)
    {
        var ext = Path.GetExtension(token);
        return ext.Equals(".js", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".mjs", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cjs", StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> SplitCmdTokens(string raw)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return tokens;
        }

        var current = new System.Text.StringBuilder();
        var inQuotes = false;

        foreach (var ch in raw)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }

                continue;
            }

            current.Append(ch);
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    [GeneratedRegex(
        @"(?:""%_prog%""|""[^""]*node(?:\.exe)?""|\bnode(?:\.exe)?)\s+(?<args>.+?)\s+%\*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NpmNodeShimRegex();

    [GeneratedRegex(
        @"(?:^|[&|]\s*|@)""(?<exe>[^""]+\.exe)""(?<args>.*?)\s+%\*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DirectExeShimRegex();
}
