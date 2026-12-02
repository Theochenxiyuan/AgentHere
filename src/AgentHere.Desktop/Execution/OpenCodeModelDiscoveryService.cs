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

internal sealed class OpenCodeModelDiscoveryService : IDisposable
{
    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan CliTimeout = TimeSpan.FromSeconds(8);

    private readonly WindowsCommandShimResolver _shimResolver;
    private readonly HttpClient _httpClient;

    public OpenCodeModelDiscoveryService(WindowsCommandShimResolver shimResolver)
    {
        _shimResolver = shimResolver;
        _httpClient = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = ApiTimeout,
        };
    }

    public async Task<ModelDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        // 1. Prefer live local OpenCode service API (fast and includes human-friendly model names)
        var apiModels = await TryDiscoverFromLocalApiAsync(cancellationToken).ConfigureAwait(false);
        if (apiModels.Count > 0)
        {
            return new ModelDiscoveryResult(
                Succeeded: true,
                Models: apiModels,
                SourceLabel: Loc.Get("Str_Discovery_Source_LocalService"));
        }

        // 2. Fallback to `opencode models` CLI (works even when desktop apps are closed)
        var cliResult = await TryDiscoverFromCliAsync(cancellationToken).ConfigureAwait(false);
        if (cliResult.Succeeded)
        {
            // If CLI succeeded, check if local API warmed up and can enrich display names
            var enriched = await TryEnrichFromLocalApiAsync(cliResult.Models, cancellationToken).ConfigureAwait(false);
            return cliResult with { Models = enriched };
        }

        return new ModelDiscoveryResult(
            Succeeded: false,
            Models: [],
            SourceLabel: string.Empty,
            ErrorMessage: cliResult.ErrorMessage ?? Loc.Get("Str_Discovery_Err_NoServiceOrCli"));
    }

    private async Task<IReadOnlyList<ModelOption>> TryDiscoverFromLocalApiAsync(CancellationToken cancellationToken)
    {
        var endpoint = ReadOpenCodeServiceEndpoint();
        if (endpoint is null)
        {
            return [];
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(ApiTimeout);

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

    private async Task<IReadOnlyList<ModelOption>> TryEnrichFromLocalApiAsync(
        IReadOnlyList<ModelOption> cliModels,
        CancellationToken cancellationToken)
    {
        if (cliModels.Count == 0)
        {
            return cliModels;
        }

        var apiModels = await TryDiscoverFromLocalApiAsync(cancellationToken).ConfigureAwait(false);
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

    private async Task<ModelDiscoveryResult> TryDiscoverFromCliAsync(CancellationToken cancellationToken)
    {
        ResolvedCommand resolved;
        try
        {
            resolved = _shimResolver.Resolve("opencode");
        }
        catch (Exception)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_NotInPath"));
        }

        if (!File.Exists(resolved.FileName) && string.Equals(resolved.FileName, "opencode", StringComparison.OrdinalIgnoreCase))
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_NotInPath"));
        }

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

        startInfo.ArgumentList.Add("models");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_CannotStartCli"));
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(CliTimeout);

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

                return new ModelDiscoveryResult(false, [], string.Empty, Loc.Get("Str_Discovery_Err_Timeout"));
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);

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
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new ModelDiscoveryResult(false, [], string.Empty, Loc.Format("Str_Discovery_Err_ReadFailed", exception.Message));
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
