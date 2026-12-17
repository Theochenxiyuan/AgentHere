using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.History;

namespace AgentHere.Core.Execution;

/// <summary>Separates HTTP delivery from desktop navigation so a failed jump cannot resubmit a task.</summary>
public sealed class OpenCodeSessionLauncher(HttpClient client, Action<string> log)
{
    private enum Receipt { Accepted, Rejected, Unknown }

    public async Task<PromptLaunchResult> LaunchAsync(
        TargetProfile target,
        OpenCodeDesktopLaunchPlan plan,
        OpenCodeServiceEndpoint? endpoint,
        Action<string> openLink,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var hasPrompt = !string.IsNullOrWhiteSpace(plan.ComposedPrompt);
        PromptLaunchResult Fallback()
        {
            cancellationToken.ThrowIfCancellationRequested();
            openLink(plan.DeepLinkUri);
            return hasPrompt ? PromptLaunchResult.PrefillOnly : PromptLaunchResult.Succeeded;
        }

        if (endpoint is null)
        {
            return Fallback();
        }

        // Only retry against versions with the documented client-supplied ID contract.
        var canRetry = Version.TryParse(endpoint.Version, out var version) && version >= new Version(2, 6);
        var requestedId = canRetry ? $"ses_{Guid.CreateVersion7():N}" : null;
        var createBody = OpenCodeDesktopDeepLinkBuilder.BuildCreateSessionRequestBody(
            plan.NormalizedDirectory, plan.ModelId, requestedId);
        var session = await PostAsync(endpoint, "/api/session", createBody, requestedId, cancellationToken)
            .ConfigureAwait(false);
        if (session.Id is not { } sessionId)
        {
            return Fallback();
        }

        var link = OpenCodeDesktopDeepLinkBuilder.BuildSessionDeepLink(target, sessionId);
        if (!hasPrompt)
        {
            openLink(link);
            return PromptLaunchResult.Succeeded;
        }

        var text = plan.ComposedPrompt;
        var messageId = canRetry ? $"msg_{Guid.CreateVersion7():N}" : null;
        var body = messageId is null
            ? JsonSerializer.Serialize(new { text })
            : JsonSerializer.Serialize(new { id = messageId, text });
        var prompt = await PostAsync(endpoint, $"/api/session/{Uri.EscapeDataString(sessionId)}/prompt",
            body, messageId, cancellationToken).ConfigureAwait(false);
        if (prompt.Status == Receipt.Rejected)
        {
            return Fallback();
        }

        // A lost response can mean the task is already running. Only open the original session.
        var confirmed = prompt.Status == Receipt.Accepted;
        try
        {
            openLink(link);
        }
        catch (Exception exception)
        {
            log($"OpenCode session {sessionId} could not be opened: {exception.Message}");
            return confirmed ? PromptLaunchResult.SentButNotOpened : PromptLaunchResult.DeliveryUnconfirmed;
        }

        return confirmed ? PromptLaunchResult.Succeeded : PromptLaunchResult.DeliveryUnconfirmed;
    }

    private async Task<(string? Id, Receipt Status)> PostAsync(
        OpenCodeServiceEndpoint endpoint, string path, string body, string? expectedId, CancellationToken cancellationToken)
    {
        var attempts = expectedId is null ? 1 : 2;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.BaseUrl + path)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = CreateBasicAuth(endpoint.Password);
            try
            {
                using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    var id = OpenCodeDesktopDeepLinkBuilder.TryParseResponseId(json);
                    if (expectedId is null || id == expectedId)
                    {
                        return (id, Receipt.Accepted);
                    }

                    if (id is not null)
                    {
                        // A server that ignored our ID may not deduplicate a second request.
                        log($"OpenCode POST {path}: unexpected response ID.");
                        return (null, Receipt.Unknown);
                    }

                    log($"OpenCode POST {path}: missing response ID.");
                }
                else
                {
                    log($"OpenCode POST {path}: HTTP {(int)response.StatusCode}.");
                    if ((int)response.StatusCode is >= 400 and < 500 && response.StatusCode != HttpStatusCode.RequestTimeout)
                    {
                        // A rejection on retry cannot disprove acceptance of the first attempt.
                        return (null, attempt == 0 ? Receipt.Rejected : Receipt.Unknown);
                    }
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                log($"OpenCode POST {path}: {exception.GetType().Name}.");
            }
        }

        return (null, Receipt.Unknown);
    }

    public static AuthenticationHeaderValue CreateBasicAuth(string password) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"opencode:{password}")));
}
