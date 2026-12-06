using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Execution;

public sealed record OpenChamberLocalConfig(
    int Port,
    string? ClientToken,
    bool HasUiPassword)
{
    public string BaseUrl => $"http://127.0.0.1:{Port}";
}

public sealed record OpenChamberSessionRequest(
    string NormalizedDirectory,
    string ComposedPrompt,
    string? ModelId = null);

public sealed record OpenChamberCreateSessionResult(
    string SessionId,
    bool PromptDispatched,
    string? PromptError);

public sealed record OpenChamberHealthStatus(
    bool IsServerOk,
    bool IsOpenCodeReady,
    int? OpenCodePort,
    string? LastOpenCodeError)
{
    public bool IsReadyForSessions =>
        IsServerOk &&
        IsOpenCodeReady &&
        OpenCodePort is > 0;
}

public static class OpenChamberLaunchHelper
{
    public const int DefaultPort = 3000;

    public static OpenChamberSessionRequest BuildSessionRequest(
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        ArgumentNullException.ThrowIfNull(invocation);

        var normalizedDir = NormalizeDirectory(invocation.Cwd);
        var composedPrompt = PromptComposer.Compose(
            normalizedDir,
            invocation.SelectedPaths,
            invocation.Prompt,
            templates,
            invocation.SelectedText,
            invocation.PastedTexts,
            invocation.AdditionalInstructions);

        return new OpenChamberSessionRequest(
            NormalizedDirectory: normalizedDir,
            ComposedPrompt: composedPrompt,
            ModelId: ModelSelectionHelper.NormalizeProviderModel(invocation.ModelId));
    }

    public static string BuildCreateSessionRequestBody(OpenChamberSessionRequest sessionRequest)
    {
        ArgumentNullException.ThrowIfNull(sessionRequest);

        var hasPrompt = !string.IsNullOrWhiteSpace(sessionRequest.ComposedPrompt);
        var normalizedModel = ModelSelectionHelper.NormalizeProviderModel(sessionRequest.ModelId);
        var hasModel = !string.IsNullOrEmpty(normalizedModel);

        object payloadObject = (hasPrompt, hasModel) switch
        {
            (true, true) => new
            {
                directory = sessionRequest.NormalizedDirectory,
                prompt = sessionRequest.ComposedPrompt,
                model = normalizedModel,
            },
            (true, false) => new
            {
                directory = sessionRequest.NormalizedDirectory,
                prompt = sessionRequest.ComposedPrompt,
            },
            (false, true) => new
            {
                directory = sessionRequest.NormalizedDirectory,
                model = normalizedModel,
            },
            (false, false) => new
            {
                directory = sessionRequest.NormalizedDirectory,
            },
        };

        return JsonSerializer.Serialize(payloadObject);
    }

    public static string BuildSessionDeepLink(TargetProfile target, string sessionId)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new ArgumentException("Session ID cannot be empty.", nameof(sessionId));
        }

        var scheme = string.IsNullOrWhiteSpace(target.ProtocolScheme)
            ? "openchamber"
            : target.ProtocolScheme.Trim();

        return $"{scheme}://session/{Uri.EscapeDataString(sessionId.Trim())}";
    }

    public static OpenChamberLocalConfig? TryParseSettingsJson(string? json)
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

            int? port = null;
            if (root.TryGetProperty("desktopLocalPort", out var portProp))
            {
                if (portProp.ValueKind == JsonValueKind.Number && portProp.TryGetInt32(out var numericPort))
                {
                    port = numericPort;
                }
                else if (portProp.ValueKind == JsonValueKind.String && int.TryParse(portProp.GetString(), out var strPort))
                {
                    port = strPort;
                }
            }

            if (port is null or <= 0 or > 65535)
            {
                return null;
            }

            string? clientToken = null;
            if (root.TryGetProperty("desktopLocalClientToken", out var tokenProp) &&
                tokenProp.ValueKind == JsonValueKind.String)
            {
                var value = tokenProp.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    clientToken = value;
                }
            }

            var hasUiPassword = root.TryGetProperty("desktopUiPassword", out var pwdProp) &&
                                pwdProp.ValueKind == JsonValueKind.String &&
                                !string.IsNullOrWhiteSpace(pwdProp.GetString());

            return new OpenChamberLocalConfig(port.Value, clientToken, hasUiPassword);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static OpenChamberCreateSessionResult? TryParseCreateSessionResponse(string? json)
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

            string? sessionId = null;
            if (root.TryGetProperty("sessionId", out var idProp) && idProp.ValueKind == JsonValueKind.String)
            {
                sessionId = idProp.GetString()?.Trim();
            }
            else if (root.TryGetProperty("sessionID", out var upperIdProp) && upperIdProp.ValueKind == JsonValueKind.String)
            {
                sessionId = upperIdProp.GetString()?.Trim();
            }

            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return null;
            }

            var promptDispatched = root.TryGetProperty("promptDispatched", out var dispatchedProp) &&
                                   dispatchedProp.ValueKind == JsonValueKind.True;
            var promptError = root.TryGetProperty("promptError", out var errProp) && errProp.ValueKind == JsonValueKind.String
                ? errProp.GetString()?.Trim()
                : null;

            return new OpenChamberCreateSessionResult(sessionId, promptDispatched, promptError);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static OpenChamberHealthStatus? TryParseHealthResponse(string? json)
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

            var isServerOk = root.TryGetProperty("status", out var statusProp) &&
                             statusProp.ValueKind == JsonValueKind.String &&
                             string.Equals(statusProp.GetString()?.Trim(), "ok", StringComparison.OrdinalIgnoreCase);

            var isOpenCodeReady = root.TryGetProperty("isOpenCodeReady", out var readyProp) &&
                                  readyProp.ValueKind == JsonValueKind.True;

            int? openCodePort = null;
            if (root.TryGetProperty("openCodePort", out var portProp) &&
                portProp.ValueKind == JsonValueKind.Number &&
                portProp.TryGetInt32(out var parsedPort) &&
                parsedPort > 0)
            {
                openCodePort = parsedPort;
            }

            string? lastError = null;
            if (root.TryGetProperty("lastOpenCodeError", out var errProp) &&
                errProp.ValueKind == JsonValueKind.String)
            {
                var trimmed = errProp.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                {
                    lastError = trimmed;
                }
            }

            return new OpenChamberHealthStatus(isServerOk, isOpenCodeReady, openCodePort, lastError);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string NormalizeDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException(CoreStrings.WorkingDirectoryEmpty);
        }

        var fullPath = Path.GetFullPath(directory.Trim());
        var root = Path.GetPathRoot(fullPath);
        if (!string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
        {
            fullPath = Path.TrimEndingDirectorySeparator(fullPath);
        }

        return fullPath;
    }
}
