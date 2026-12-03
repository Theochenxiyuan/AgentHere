using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.Execution;

internal sealed record ModelDiscoveryResult(
    bool Succeeded,
    IReadOnlyList<ModelOption> Models,
    string SourceLabel,
    string? ErrorMessage = null);

internal sealed class TargetModelDiscoveryService : IDisposable
{
    private static readonly TimeSpan OpenCodeApiTimeout = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan OpenCodeCliTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan GeneralCliTimeout = TimeSpan.FromSeconds(15);

    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly HttpClient _httpClient;

    public TargetModelDiscoveryService(WindowsCommandShimResolver shimResolver)
    {
        _shimResolver = shimResolver;
        _httpClient = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = OpenCodeApiTimeout,
        };
    }

    public static bool CanDiscover(TargetProfile target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsOpenCodeTarget(target) ||
               string.Equals(target.Id, "pi", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(target.Id, "omp", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(target.Id, "antigravity", StringComparison.OrdinalIgnoreCase);
    }

    public Task<ModelDiscoveryResult> DiscoverAsync(
        TargetProfile target,
        string? executableOverride = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (IsOpenCodeTarget(target))
        {
            var openCodeCliExe = string.Equals(target.Id, "opencode", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(executableOverride)
                ? executableOverride.Trim()
                : "opencode";
            return DiscoverOpenCodeAsync(openCodeCliExe, cancellationToken);
        }

        var effectiveExe = !string.IsNullOrWhiteSpace(executableOverride)
            ? executableOverride.Trim()
            : target.Executable;

        if (string.Equals(target.Id, "pi", StringComparison.OrdinalIgnoreCase))
        {
            return RunCliDiscoveryAsync(
                executable: effectiveExe,
                arguments: ["--list-models"],
                sourceLabel: "pi --list-models",
                targetDisplayName: target.DisplayName,
                parser: ModelSelectionHelper.ParsePiListModelsOutput,
                timeout: GeneralCliTimeout,
                cancellationToken: cancellationToken);
        }

        if (string.Equals(target.Id, "omp", StringComparison.OrdinalIgnoreCase))
        {
            return RunCliDiscoveryAsync(
                executable: effectiveExe,
                arguments: ["models", "--json"],
                sourceLabel: "omp models --json",
                targetDisplayName: target.DisplayName,
                parser: ModelSelectionHelper.ParseOmpModelsJson,
                timeout: GeneralCliTimeout,
                cancellationToken: cancellationToken);
        }

        if (string.Equals(target.Id, "antigravity", StringComparison.OrdinalIgnoreCase))
        {
            return RunCliDiscoveryAsync(
                executable: effectiveExe,
                arguments: ["models"],
                sourceLabel: "agy models",
                targetDisplayName: target.DisplayName,
                parser: ModelSelectionHelper.ParseAntigravityModelsOutput,
                timeout: GeneralCliTimeout,
                cancellationToken: cancellationToken);
        }

        return Task.FromResult(new ModelDiscoveryResult(
            Succeeded: false,
            Models: [],
            SourceLabel: string.Empty,
            ErrorMessage: Loc.Format("Str_Discovery_Err_UnsupportedTarget", target.DisplayName)));
    }

    private static bool IsOpenCodeTarget(TargetProfile target) =>
        string.Equals(target.Id, "opencode", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(target.Id, "opencode-desktop", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(target.Id, "openchamber", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(target.Transport, TargetTransports.OpenCodeDesktop, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(target.Transport, TargetTransports.OpenChamberDesktop, StringComparison.OrdinalIgnoreCase);

    private async Task<ModelDiscoveryResult> DiscoverOpenCodeAsync(
        string cliExecutable,
        CancellationToken cancellationToken)
    {
        // 1. Prefer live local OpenCode service API (fast and includes human-friendly model names)
        var apiModels = await TryDiscoverFromOpenCodeLocalApiAsync(cancellationToken).ConfigureAwait(false);
        if (apiModels.Count > 0)
        {
            return new ModelDiscoveryResult(
                Succeeded: true,
                Models: apiModels,
                SourceLabel: Loc.Get("Str_Discovery_Source_LocalService"));
        }

        // 2. Fallback to `opencode models` CLI (works even when desktop apps are closed)
        var cliResult = await TryDiscoverFromOpenCodeCliAsync(cliExecutable, cancellationToken).ConfigureAwait(false);
        if (cliResult.Succeeded)
        {
            var enriched = await TryEnrichFromOpenCodeLocalApiAsync(cliResult.Models, cancellationToken).ConfigureAwait(false);
            return cliResult with { Models = enriched };
        }

        return new ModelDiscoveryResult(
            Succeeded: false,
            Models: [],
            SourceLabel: string.Empty,
            ErrorMessage: cliResult.ErrorMessage ?? Loc.Get("Str_Discovery_Err_NoServiceOrCli"));
    }

    private async Task<IReadOnlyList<ModelOption>> TryDiscoverFromOpenCodeLocalApiAsync(CancellationToken cancellationToken)
    {
        var endpoint = ReadOpenCodeServiceEndpoint();
        if (endpoint is null)
        {
            return [];
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(OpenCodeApiTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{endpoint.BaseUrl}/api/model");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"opencode:{endpoint.Password}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);

            using var response = await _httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return [];
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return ModelSelectionHelper.ParseOpenCodeApiModelsJson(json);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return [];
        }
    }

    private async Task<IReadOnlyList<ModelOption>> TryEnrichFromOpenCodeLocalApiAsync(
        IReadOnlyList<ModelOption> cliModels,
        CancellationToken cancellationToken)
    {
        if (cliModels.Count == 0)
        {
            return cliModels;
        }

        var apiModels = await TryDiscoverFromOpenCodeLocalApiAsync(cancellationToken).ConfigureAwait(false);
        if (apiModels.Count == 0)
        {
            return cliModels;
        }

        var labelMap = apiModels
            .Where(m => !string.IsNullOrWhiteSpace(m.Label))
            .ToDictionary(m => m.Id, m => m.Label, StringComparer.OrdinalIgnoreCase);

        if (labelMap.Count == 0)
        {
            return cliModels;
        }

        return cliModels
            .Select(m => labelMap.TryGetValue(m.Id, out var label) && !string.IsNullOrWhiteSpace(label)
                ? m with { Label = label }
                : m)
            .ToArray();
    }

    private async Task<ModelDiscoveryResult> TryDiscoverFromOpenCodeCliAsync(
        string cliExecutable,
        CancellationToken cancellationToken)
    {
        ResolvedCommand resolved;
        try
        {
            resolved = _shimResolver.Resolve(cliExecutable);
        }
        catch (Exception)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_NotInPath"));
        }

        if (!File.Exists(resolved.FileName) &&
            string.Equals(resolved.FileName, cliExecutable, StringComparison.OrdinalIgnoreCase))
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_NotInPath"));
        }

        var (ok, stdout, error) = await ExecuteCliProcessAsync(
            resolved,
            ["models"],
            OpenCodeCliTimeout,
            cannotStartMessage: Loc.Get("Str_Discovery_Err_CannotStartCli"),
            timeoutMessage: Loc.Get("Str_Discovery_Err_Timeout"),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!ok)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, error);
        }

        var models = ModelSelectionHelper.ParseOpenCodeModelsCliOutput(stdout);
        if (models.Count == 0)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_NoModels"));
        }

        return new ModelDiscoveryResult(
            Succeeded: true,
            Models: models,
            SourceLabel: "opencode models");
    }

    private async Task<ModelDiscoveryResult> RunCliDiscoveryAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string sourceLabel,
        string targetDisplayName,
        Func<string, IReadOnlyList<ModelOption>> parser,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ResolvedCommand resolved;
        try
        {
            resolved = _shimResolver.Resolve(executable);
        }
        catch (Exception)
        {
            return new ModelDiscoveryResult(
                false,
                [],
                string.Empty,
                Loc.Format("Str_Discovery_Err_CliNotInPath", executable));
        }

        if (!File.Exists(resolved.FileName) &&
            string.Equals(resolved.FileName, executable, StringComparison.OrdinalIgnoreCase))
        {
            return new ModelDiscoveryResult(
                false,
                [],
                string.Empty,
                Loc.Format("Str_Discovery_Err_CliNotInPath", executable));
        }

        var (ok, stdout, error) = await ExecuteCliProcessAsync(
            resolved,
            arguments,
            timeout,
            cannotStartMessage: Loc.Format("Str_Discovery_Err_CannotStartCommand", sourceLabel),
            timeoutMessage: Loc.Format("Str_Discovery_Err_CliTimeout", targetDisplayName),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!ok)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, error);
        }

        var models = parser(stdout);
        if (models.Count == 0)
        {
            return new ModelDiscoveryResult(
                false,
                [],
                string.Empty,
                Loc.Format("Str_Discovery_Err_CliNoModels", targetDisplayName));
        }

        return new ModelDiscoveryResult(
            Succeeded: true,
            Models: models,
            SourceLabel: sourceLabel);
    }

    private static async Task<(bool Ok, string Stdout, string? ErrorMessage)> ExecuteCliProcessAsync(
        ResolvedCommand resolved,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        string cannotStartMessage,
        string timeoutMessage,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = resolved.FileName,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var prefixArg in resolved.PrefixArguments)
        {
            startInfo.ArgumentList.Add(prefixArg);
        }

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return (false, string.Empty, cannotStartMessage);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout);

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);

            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                return (false, string.Empty, timeoutMessage);
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);
            return (true, stdout, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return (false, string.Empty, Loc.Format("Str_Discovery_Err_ReadFailed", exception.Message));
        }
    }

    private static OpenCodeServiceEndpoint? ReadOpenCodeServiceEndpoint()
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

    public void Dispose() => _httpClient.Dispose();
}
