using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed class OpenChamberDesktopLauncher : IDisposable
{
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ColdStartTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan ColdStartPollInterval = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan SessionCreateTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan TransientRetryDelay = TimeSpan.FromMilliseconds(600);
    private const int MaxTransientRetries = 3;

    private readonly TargetProber _targetProber;
    private readonly HttpClient _httpClient;

    public OpenChamberDesktopLauncher(TargetProber targetProber)
    {
        _targetProber = targetProber;
        _httpClient = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = SessionCreateTimeout,
        };
    }

    public async Task LaunchAsync(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates,
        CancellationToken cancellationToken = default)
    {
        var sessionRequest = OpenChamberLaunchHelper.BuildSessionRequest(invocation, templates);
        var effectiveRequest = invocation.Mode == LaunchMode.OpenAgent
            ? sessionRequest with { ComposedPrompt = string.Empty }
            : sessionRequest;
        var launchTarget = ResolveLaunchTarget(target);

        var config = await EnsureLocalServerReadyAsync(launchTarget, effectiveRequest.NormalizedDirectory, cancellationToken)
            .ConfigureAwait(false);

        var created = await CreateSessionAsync(config, effectiveRequest, cancellationToken)
            .ConfigureAwait(false);

        var sessionUri = OpenChamberLaunchHelper.BuildSessionDeepLink(target, created.SessionId);
        OpenDeepLink(launchTarget, sessionUri, effectiveRequest.NormalizedDirectory);
    }

    private async Task<OpenChamberLocalConfig> EnsureLocalServerReadyAsync(
        DesktopLaunchTarget launchTarget,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        var current = ReadLocalConfig();
        var currentHealth = current is not null
            ? await ProbeHealthAsync(current, cancellationToken).ConfigureAwait(false)
            : null;

        if (current is not null && currentHealth?.IsReadyForSessions == true)
        {
            return current;
        }

        // Only spawn OpenChamber.exe if the HTTP server itself is not yet up
        if (currentHealth?.IsServerOk != true)
        {
            if (string.IsNullOrWhiteSpace(launchTarget.ExecutablePath))
            {
                throw new InvalidOperationException(
                    Loc.Get("Str_OpenChamber_Err_CannotStartManual"));
            }

            StartDesktopExecutableOnly(launchTarget.ExecutablePath, workingDirectory);
        }

        string? lastError = currentHealth?.LastOpenCodeError;
        var deadline = DateTimeOffset.UtcNow + ColdStartTimeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(ColdStartPollInterval, cancellationToken).ConfigureAwait(false);

            var candidate = ReadLocalConfig();
            if (candidate is null)
            {
                continue;
            }

            var health = await ProbeHealthAsync(candidate, cancellationToken).ConfigureAwait(false);
            if (health is null)
            {
                continue;
            }

            if (health.IsReadyForSessions)
            {
                return candidate;
            }

            if (!string.IsNullOrWhiteSpace(health.LastOpenCodeError))
            {
                lastError = health.LastOpenCodeError;
            }
        }

        WriteErrorLog($"OpenChamber engine not ready before timeout. lastError={lastError}");
        throw new TimeoutException(
            Loc.Get("Str_OpenChamber_Err_StartingTimeout"));
    }

    private async Task<OpenChamberHealthStatus?> ProbeHealthAsync(
        OpenChamberLocalConfig config,
        CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(HealthTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{config.BaseUrl}/health");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await _httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return OpenChamberLaunchHelper.TryParseHealthResponse(json);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    private async Task<OpenChamberCreateSessionResult> CreateSessionAsync(
        OpenChamberLocalConfig config,
        OpenChamberSessionRequest sessionRequest,
        CancellationToken cancellationToken)
    {
        var body = OpenChamberLaunchHelper.BuildCreateSessionRequestBody(sessionRequest);

        for (var attempt = 0; attempt <= MaxTransientRetries; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{config.BaseUrl}/api/openchamber/sessions")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            if (!string.IsNullOrWhiteSpace(config.ClientToken))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ClientToken);
            }

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new InvalidOperationException(
                    Loc.Get("Str_OpenChamber_Err_AuthRejected"));
            }

            if (response.IsSuccessStatusCode)
            {
                var parsed = OpenChamberLaunchHelper.TryParseCreateSessionResponse(responseText);
                if (parsed is null)
                {
                    throw new InvalidOperationException(Loc.Get("Str_OpenChamber_Err_UnexpectedResponse"));
                }

                return parsed;
            }

            var detail = TryExtractErrorMessage(responseText) ?? $"HTTP {(int)response.StatusCode}";
            var isTransientNotReady =
                response.StatusCode == HttpStatusCode.ServiceUnavailable ||
                detail.Contains("OpenCode port is not available", StringComparison.OrdinalIgnoreCase) ||
                detail.Contains("not ready", StringComparison.OrdinalIgnoreCase);

            if (isTransientNotReady && attempt < MaxTransientRetries)
            {
                await Task.Delay(TransientRetryDelay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            WriteErrorLog($"create session failed: {detail}");
            if (response.StatusCode == HttpStatusCode.BadRequest && !string.IsNullOrWhiteSpace(sessionRequest.ModelId))
            {
                throw new InvalidOperationException(Loc.Format("Str_OpenChamber_Err_CreateSessionModel", detail));
            }

            throw new InvalidOperationException(Loc.Get("Str_OpenChamber_Err_CreateSession"));
        }

        throw new InvalidOperationException(Loc.Get("Str_OpenChamber_Err_CreateSession"));
    }

    private DesktopLaunchTarget ResolveLaunchTarget(TargetProfile target)
    {
        if (target.HasExecutableOverride)
        {
            var probe = _targetProber.Probe(target, target.Executable);
            if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
            {
                throw new FileNotFoundException(
                    Loc.Format("Str_OpenChamber_Err_OverrideNotFound", target.Executable),
                    target.Executable);
            }

            return new DesktopLaunchTarget(
                UseRegisteredProtocol: false,
                ExecutablePath: probe.LocatedPath);
        }

        var hasProtocol = _targetProber.HasRegisteredProtocol(target);
        var detectedProbe = _targetProber.Probe(target);
        if (!hasProtocol && (!detectedProbe.Found || string.IsNullOrWhiteSpace(detectedProbe.LocatedPath)))
        {
            throw new FileNotFoundException(
                Loc.Get("Str_OpenChamber_Err_NotDetected"));
        }

        return new DesktopLaunchTarget(
            UseRegisteredProtocol: hasProtocol,
            ExecutablePath: detectedProbe.LocatedPath);
    }

    private static OpenChamberLocalConfig? ReadLocalConfig()
    {
        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config",
            "openchamber",
            "settings.json");
        if (!File.Exists(settingsPath))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(settingsPath, Encoding.UTF8);
            return OpenChamberLaunchHelper.TryParseSettingsJson(json);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? TryExtractErrorMessage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("error", out var errProp) &&
                errProp.ValueKind == JsonValueKind.String)
            {
                return errProp.GetString()?.Trim();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static void OpenDeepLink(DesktopLaunchTarget target, string deepLinkUri, string workingDirectory)
    {
        if (target.UseRegisteredProtocol)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = deepLinkUri,
                UseShellExecute = true,
            };
            using var _ = Process.Start(startInfo);
            return;
        }

        if (string.IsNullOrWhiteSpace(target.ExecutablePath))
        {
            throw new InvalidOperationException(Loc.Get("Str_OpenChamber_Err_NotDetected"));
        }

        var exeStartInfo = new ProcessStartInfo
        {
            FileName = target.ExecutablePath,
            WorkingDirectory = Directory.Exists(workingDirectory)
                ? workingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = false,
        };
        exeStartInfo.ArgumentList.Add(deepLinkUri);

        using var started = Process.Start(exeStartInfo);
        if (started is null)
        {
            throw new InvalidOperationException(Loc.Get("Str_OpenChamber_Err_CannotStart"));
        }
    }

    private static void StartDesktopExecutableOnly(string executablePath, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = Directory.Exists(workingDirectory)
                ? workingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        using var _ = Process.Start(startInfo);
    }

    private static void WriteErrorLog(string message)
    {
        try
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AgentHere",
                "logs");
            Directory.CreateDirectory(logDirectory);
            File.AppendAllText(
                Path.Combine(logDirectory, "openchamber-launch.log"),
                $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose() => _httpClient.Dispose();

    private sealed record DesktopLaunchTarget(bool UseRegisteredProtocol, string? ExecutablePath);
}
