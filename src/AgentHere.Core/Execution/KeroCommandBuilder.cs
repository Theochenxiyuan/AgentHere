namespace AgentHere.Core.Execution;

public static class KeroCommandBuilder
{
    public static IReadOnlyList<string> BuildNewSessionArguments(ExecutionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var args = new List<string>(6 + payload.Arguments.Count)
        {
            "new",
        };

        if (!string.IsNullOrWhiteSpace(payload.Cwd))
        {
            args.Add("--dir");
            args.Add(payload.Cwd);
        }

        args.Add("--focus");
        args.Add("--");
        args.Add(payload.FileName);
        args.AddRange(payload.Arguments);
        return args;
    }

    public static IReadOnlyList<string> BuildFocusSessionArguments(string sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        return ["focus", sessionId.Trim()];
    }

    public static string? TryParseCreatedSessionId(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return null;
        }

        foreach (var line in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                return trimmed;
            }
        }

        return null;
    }

    public static string? TryExtractErrorMessage(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var trimmed = output.Trim();
        if (trimmed.StartsWith("kero:", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["kero:".Length..].Trim();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    public static string? TryReadTargetExecutableFromLinkFile(string? targetFileContent)
    {
        if (string.IsNullOrWhiteSpace(targetFileContent))
        {
            return null;
        }

        foreach (var line in targetFileContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                return trimmed;
            }
        }

        return null;
    }
}
