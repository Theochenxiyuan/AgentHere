using System.Text.Encodings.Web;
using System.Text.Json;
using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public sealed record HerdrDoCommand(string CommandName, string JsonArguments);

public static class HerdrCommandBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string? FindMatchingSpaceId(string? lsJson, string targetCwd)
    {
        if (string.IsNullOrWhiteSpace(lsJson) || string.IsNullOrWhiteSpace(targetCwd))
        {
            return null;
        }

        var normalizedTarget = NormalizeDirectoryPath(targetCwd);
        if (string.IsNullOrEmpty(normalizedTarget))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(lsJson);
            if (!document.RootElement.TryGetProperty("spaces", out var spaces) ||
                spaces.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            string? firstMatch = null;
            foreach (var space in spaces.EnumerateArray())
            {
                if (!IsLocalSpace(space))
                {
                    continue;
                }

                if (!space.TryGetProperty("id", out var idElement) ||
                    idElement.ValueKind != JsonValueKind.String ||
                    !space.TryGetProperty("folder", out var folderElement) ||
                    folderElement.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var spaceId = idElement.GetString();
                var folder = folderElement.GetString();
                if (string.IsNullOrWhiteSpace(spaceId) || string.IsNullOrWhiteSpace(folder))
                {
                    continue;
                }

                if (!string.Equals(NormalizeDirectoryPath(folder), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (space.TryGetProperty("active", out var activeElement) &&
                    activeElement.ValueKind == JsonValueKind.True)
                {
                    return spaceId;
                }

                firstMatch ??= spaceId;
            }

            return firstMatch;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool HasAnyLocalSpace(string? lsJson)
    {
        if (string.IsNullOrWhiteSpace(lsJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(lsJson);
            if (!document.RootElement.TryGetProperty("spaces", out var spaces) ||
                spaces.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var space in spaces.EnumerateArray())
            {
                if (IsLocalSpace(space))
                {
                    return true;
                }
            }

            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static HerdrDoCommand BuildLaunchCommand(
        ExecutionPayload payload,
        string? openBehavior,
        string? matchingSpaceId = null,
        bool hasAnyLocalSpace = true)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var argv = new List<string>(1 + payload.Arguments.Count) { payload.FileName };
        argv.AddRange(payload.Arguments);

        var tabLabel = string.IsNullOrWhiteSpace(payload.TargetDisplayName)
            ? "AI"
            : payload.TargetDisplayName.Trim();

        var normalizedBehavior = HerdrOpenBehaviors.Normalize(openBehavior);

        if (string.Equals(normalizedBehavior, HerdrOpenBehaviors.SplitRight, StringComparison.OrdinalIgnoreCase) &&
            hasAnyLocalSpace)
        {
            var splitArgs = new Dictionary<string, object?>
            {
                ["folder"] = payload.Cwd,
                ["place"] = "right",
                ["name"] = tabLabel,
                ["argv"] = argv,
            };
            return new HerdrDoCommand("terminal.open", JsonSerializer.Serialize(splitArgs, JsonOptions));
        }

        if (string.Equals(normalizedBehavior, HerdrOpenBehaviors.ReuseSpaceTab, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(matchingSpaceId))
        {
            var tabArgs = new Dictionary<string, object?>
            {
                ["space"] = matchingSpaceId,
                ["folder"] = payload.Cwd,
                ["name"] = tabLabel,
                ["argv"] = argv,
                ["focus"] = true,
            };
            return new HerdrDoCommand("tab.new", JsonSerializer.Serialize(tabArgs, JsonOptions));
        }

        var spaceArgs = new Dictionary<string, object?>
        {
            ["folder"] = payload.Cwd,
            ["tab"] = tabLabel,
            ["argv"] = argv,
            ["focus"] = true,
        };
        return new HerdrDoCommand("space.new", JsonSerializer.Serialize(spaceArgs, JsonOptions));
    }

    public static string? TryExtractErrorMessage(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var trimmed = output.Trim();
        try
        {
            using var document = JsonDocument.Parse(trimmed);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var errorElement) &&
                errorElement.ValueKind == JsonValueKind.String)
            {
                var message = errorElement.GetString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return message.Trim();
                }
            }
        }
        catch (JsonException)
        {
        }

        return trimmed;
    }

    private static bool IsLocalSpace(JsonElement space)
    {
        if (space.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!space.TryGetProperty("machine", out var machineElement))
        {
            return true;
        }

        return machineElement.ValueKind == JsonValueKind.Null ||
            (machineElement.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(machineElement.GetString()));
    }

    private static string NormalizeDirectoryPath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path.Trim());
            var root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root) && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                return full;
            }

            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim().TrimEnd('\\', '/');
        }
    }
}
