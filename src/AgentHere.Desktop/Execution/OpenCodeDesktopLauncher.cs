using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed class OpenCodeDesktopLauncher : IDisposable
{
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ColdStartTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ColdStartPollInterval = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan ApiRequestTimeout = TimeSpan.FromSeconds(15);

    private readonly TargetProber _targetProber;
    private readonly HttpClient _httpClient;

    public OpenCodeDesktopLauncher(TargetProber targetProber)
    {
        _targetProber = targetProber;
        _httpClient = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            Timeout = ApiRequestTimeout,
        };
    }

    public async Task<PromptLaunchResult> LaunchAsync(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate> templates,
        CancellationToken cancellationToken = default)
    {
        var plan = OpenCodeDesktopDeepLinkBuilder.Build(target, invocation, templates);
        var resolvedTarget = ResolveLaunchTarget(target);

        var effectivePlan = invocation.Mode == LaunchMode.OpenAgent
            ? plan with { ComposedPrompt = string.Empty }
            : plan;

        OpenCodeServiceEndpoint? endpoint;
        try
        {
            endpoint = await EnsureLocalServiceReadyAsync(resolvedTarget, plan.NormalizedDirectory, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            WriteFallbackLog($"OpenCode Desktop service unavailable: {exception.Message}");
            endpoint = null;
        }

        var launcher = new OpenCodeSessionLauncher(_httpClient, WriteFallbackLog);
        return await launcher.LaunchAsync(target, effectivePlan, endpoint,
            uri => OpenDeepLink(resolvedTarget, uri, plan.NormalizedDirectory), cancellationToken).ConfigureAwait(false);
    }

    private async Task<OpenCodeServiceEndpoint?> EnsureLocalServiceReadyAsync(
        DesktopLaunchTarget launchTarget,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        var current = ReadServiceEndpoint();
        if (current is not null && await IsServiceHealthyAsync(current, cancellationToken).ConfigureAwait(false))
        {
            return current;
        }

        // Cold-start OpenCode Desktop if we have an executable path, then poll service.json
        if (string.IsNullOrWhiteSpace(launchTarget.ExecutablePath))
        {
            return null;
        }

        StartDesktopExecutableOnly(launchTarget.ExecutablePath, workingDirectory);

        var deadline = DateTimeOffset.UtcNow + ColdStartTimeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(ColdStartPollInterval, cancellationToken).ConfigureAwait(false);

            var candidate = ReadServiceEndpoint();
            if (candidate is not null && await IsServiceHealthyAsync(candidate, cancellationToken).ConfigureAwait(false))
            {
                return candidate;
            }
        }

        return null;
    }

    private async Task<bool> IsServiceHealthyAsync(OpenCodeServiceEndpoint endpoint, CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(HealthTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{endpoint.BaseUrl}/api/info");
            request.Headers.Authorization = OpenCodeSessionLauncher.CreateBasicAuth(endpoint.Password);

            using var response = await _httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private DesktopLaunchTarget ResolveLaunchTarget(TargetProfile target)
    {
        if (target.HasExecutableOverride)
        {
            var probe = _targetProber.Probe(target, target.Executable);
            if (!probe.Found || string.IsNullOrWhiteSpace(probe.LocatedPath))
            {
                throw new FileNotFoundException(
                    Loc.Format("Str_OpenCodeDesktop_Err_OverrideNotFound", target.Executable),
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
                Loc.Get("Str_OpenCodeDesktop_Err_NotDetected"));
        }

        return new DesktopLaunchTarget(
            UseRegisteredProtocol: hasProtocol,
            ExecutablePath: detectedProbe.LocatedPath);
    }

    private static OpenCodeServiceEndpoint? ReadServiceEndpoint()
    {
        var xdgState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        var stateRoot = !string.IsNullOrWhiteSpace(xdgState)
            ? xdgState.Trim()
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local",
                "state");

        var servicePath = Path.Combine(stateRoot, "opencode", "service.json");
        if (!File.Exists(servicePath))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(servicePath, Encoding.UTF8);
            return OpenCodeDesktopDeepLinkBuilder.TryParseServiceJson(json);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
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
            try
            {
                using var _ = Process.Start(startInfo);
                return;
            }
            catch (System.ComponentModel.Win32Exception exception) when (
                exception.NativeErrorCode != 1223 && target.ExecutablePath is not null)
            {
                // Retry only navigation with the same URI via the detected executable.
            }
        }

        if (string.IsNullOrWhiteSpace(target.ExecutablePath))
        {
            throw new InvalidOperationException(Loc.Get("Str_OpenCodeDesktop_Err_NotDetected"));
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
            throw new InvalidOperationException(Loc.Get("Str_OpenCodeDesktop_Err_CannotStart"));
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

    private static void WriteFallbackLog(string message)
    {
        try
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AgentHere",
                "logs");
            Directory.CreateDirectory(logDirectory);
            File.WriteAllText(
                Path.Combine(logDirectory, "opencode-desktop-api-fallback.log"),
                $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose() => _httpClient.Dispose();

    private sealed record DesktopLaunchTarget(bool UseRegisteredProtocol, string? ExecutablePath);
}
