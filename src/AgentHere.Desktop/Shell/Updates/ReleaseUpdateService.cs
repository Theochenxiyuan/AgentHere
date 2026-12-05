using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

internal enum UpdateCheckOutcomeKind
{
    UpToDate,
    UpdateAvailable,
    NoPublishedRelease,
    Error,
}

internal sealed record UpdateCheckOutcome(
    UpdateCheckOutcomeKind Kind,
    string CurrentVersion,
    ReleaseCheckResult? Release = null,
    string? ErrorMessage = null)
{
    public string? LatestVersion => Release?.LatestVersion;
}

internal static class ReleaseUpdateService
{
#if DEBUG
    private const string ApiUrlOverrideVariable = "AGENTHERE_UPDATE_API_URL";
#endif

    // Must stay above Http: static initializers run in textual order and CreateClient reads UserAgent.
    public static ProductInfoHeaderValue UserAgent { get; } =
        new("AgentHere", AppVersionHelper.GetDisplayVersion());

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Debug builds may point at a test repository through <c>AGENTHERE_UPDATE_API_URL</c>.</summary>
    public static string LatestReleaseApiUrl
    {
        get
        {
#if DEBUG
            var overrideUrl = Environment.GetEnvironmentVariable(ApiUrlOverrideVariable);
            if (Uri.TryCreate(overrideUrl?.Trim(), UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                return uri.AbsoluteUri;
            }
#endif
            return ProjectLinks.LatestReleaseApiUrl;
        }
    }

    public static async Task<UpdateCheckOutcome> CheckForUpdatesAsync(CancellationToken cancellationToken)
    {
        var currentVersion = AppVersionHelper.GetDisplayVersion();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await Http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckOutcome(UpdateCheckOutcomeKind.NoPublishedRelease, currentVersion);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckOutcome(
                    UpdateCheckOutcomeKind.Error,
                    currentVersion,
                    ErrorMessage: $"HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var parsed = ReleaseVersionComparer.ParseLatestReleaseJson(json, currentVersion);
            if (string.IsNullOrWhiteSpace(parsed.LatestVersion))
            {
                return new UpdateCheckOutcome(UpdateCheckOutcomeKind.NoPublishedRelease, currentVersion);
            }

            return new UpdateCheckOutcome(
                parsed.HasUpdate ? UpdateCheckOutcomeKind.UpdateAvailable : UpdateCheckOutcomeKind.UpToDate,
                currentVersion,
                parsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new UpdateCheckOutcome(
                UpdateCheckOutcomeKind.Error,
                currentVersion,
                ErrorMessage: exception.Message);
        }
    }

    public static void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true,
        });
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        client.DefaultRequestHeaders.UserAgent.Add(UserAgent);
        return client;
    }
}
