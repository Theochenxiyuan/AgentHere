using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Execution;

public sealed record OpenCodeDesktopLaunchPlan(
    string DeepLinkUri,
    string NormalizedDirectory,
    string ComposedPrompt,
    bool UsesNewSessionRoute,
    string? ModelId = null);

public sealed record OpenCodeServiceEndpoint(
    string BaseUrl,
    string Password,
    int? Pid,
    string? Version);

public static class OpenCodeDesktopDeepLinkBuilder
{
    public const int MaxDeepLinkLength = 30_000;

    public static OpenCodeDesktopLaunchPlan Build(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(invocation);

        var normalizedDir = NormalizeLocalDirectory(invocation.Cwd);
        var composedPrompt = PromptComposer.Compose(
            normalizedDir,
            invocation.SelectedPaths,
            invocation.Prompt,
            templates,
            invocation.SelectedText,
            invocation.PastedTexts,
            invocation.AdditionalInstructions);

        var scheme = string.IsNullOrWhiteSpace(target.ProtocolScheme)
            ? "opencode"
            : target.ProtocolScheme.Trim();

        var encodedDir = Uri.EscapeDataString(normalizedDir);
        string deepLinkUri;
        bool usesNewSession;

        if (string.IsNullOrWhiteSpace(composedPrompt))
        {
            deepLinkUri = $"{scheme}://open-project?directory={encodedDir}";
            usesNewSession = false;
        }
        else
        {
            var encodedPrompt = Uri.EscapeDataString(composedPrompt);
            deepLinkUri = $"{scheme}://new-session?directory={encodedDir}&prompt={encodedPrompt}";
            usesNewSession = true;
        }

        if (deepLinkUri.Length > MaxDeepLinkLength)
        {
            throw new InvalidOperationException(CoreStrings.PromptTooLong);
        }

        return new OpenCodeDesktopLaunchPlan(
            DeepLinkUri: deepLinkUri,
            NormalizedDirectory: normalizedDir,
            ComposedPrompt: composedPrompt,
            UsesNewSessionRoute: usesNewSession,
            ModelId: ModelSelectionHelper.NormalizeProviderModel(invocation.ModelId));
    }

    public static string BuildCreateSessionRequestBody(string directory, string? modelId = null)
    {
        if (ModelSelectionHelper.TrySplitProviderModel(modelId, out var providerId, out var id))
        {
            return JsonSerializer.Serialize(new
            {
                location = new { directory },
                model = new
                {
                    providerID = providerId,
                    id,
                },
            });
        }

        return JsonSerializer.Serialize(new
        {
            location = new { directory },
        });
    }

    public static string BuildSessionDeepLink(TargetProfile target, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new ArgumentException("Session ID cannot be empty.", nameof(sessionId));
        }

        var scheme = string.IsNullOrWhiteSpace(target.ProtocolScheme)
            ? "opencode"
            : target.ProtocolScheme.Trim();

        return $"{scheme}://session/{Uri.EscapeDataString(sessionId.Trim())}";
    }

    public static OpenCodeServiceEndpoint? TryParseServiceJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!root.TryGetProperty("url", out var urlProp) || urlProp.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            if (!root.TryGetProperty("password", out var pwdProp) || pwdProp.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var rawUrl = urlProp.GetString()?.Trim();
            var password = pwdProp.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(rawUrl) || string.IsNullOrWhiteSpace(password))
            {
                return null;
            }

            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            var host = uri.Host == "0.0.0.0" ? "127.0.0.1" : uri.Host;
            var builder = new UriBuilder(uri)
            {
                Host = host,
                Path = string.Empty,
                Query = string.Empty,
                Fragment = string.Empty,
            };
            var baseUrl = builder.Uri.ToString().TrimEnd('/');

            int? pid = root.TryGetProperty("pid", out var pidProp) && pidProp.TryGetInt32(out var parsedPid)
                ? parsedPid
                : null;
            var version = root.TryGetProperty("version", out var verProp) && verProp.ValueKind == JsonValueKind.String
                ? verProp.GetString()?.Trim()
                : null;

            return new OpenCodeServiceEndpoint(baseUrl, password, pid, version);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? TryParseCreatedSessionId(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (root.TryGetProperty("data", out var dataProp) &&
                dataProp.ValueKind == JsonValueKind.Object &&
                dataProp.TryGetProperty("id", out var nestedId) &&
                nestedId.ValueKind == JsonValueKind.String)
            {
                var id = nestedId.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }

            if (root.TryGetProperty("id", out var directId) && directId.ValueKind == JsonValueKind.String)
            {
                var id = directId.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(id))
                {
                    return id;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string NormalizeLocalDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException(CoreStrings.WorkingDirectoryEmpty);
        }

        var trimmed = directory.Trim();
        if (ContainsUnsafeControlOrBidiChar(trimmed))
        {
            throw new InvalidOperationException(CoreStrings.WorkingDirectoryInvalidChars);
        }

        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(CoreStrings.OpenCodeDesktopUncNotSupported);
        }

        if (!IsDriveRootedPath(trimmed))
        {
            throw new InvalidOperationException(CoreStrings.OpenCodeDesktopLocalAbsoluteOnly);
        }

        var fullPath = Path.GetFullPath(trimmed);
        var root = Path.GetPathRoot(fullPath);
        if (!string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
        {
            fullPath = Path.TrimEndingDirectorySeparator(fullPath);
        }

        return fullPath;
    }

    private static bool IsDriveRootedPath(string path) =>
        path.Length >= 3 &&
        char.IsAsciiLetter(path[0]) &&
        path[1] == ':' &&
        (path[2] == '\\' || path[2] == '/');

    private static bool ContainsUnsafeControlOrBidiChar(string text)
    {
        foreach (var ch in text)
        {
            if (ch <= 0x1F || ch == 0x7F || ch == 0x061C ||
                ch == 0x200E || ch == 0x200F ||
                (ch >= 0x202A && ch <= 0x202E) ||
                (ch >= 0x2066 && ch <= 0x2069))
            {
                return true;
            }
        }

        return false;
    }
}
